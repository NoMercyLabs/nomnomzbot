// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// The Twitch <see cref="IChatPlatform"/> over the Helix API (reached through the platform-routing
/// <see cref="IChatProvider"/> for twitch-provider channels). Sending posts
/// <c>/helix/chat/messages</c> as the bot identity resolved PER BROADCASTER through <see cref="ITwitchHelixTransport"/>
/// (this provider is the chat-send owner the moderation sub-client deliberately leaves the plain send to); chat
/// enforcement delegates to <see cref="ITwitchModerationApi"/>, which resolves the tenant Guid → Twitch id internally.
///
/// This is the sole Twitch chat path: chat is read via EventSub (<c>channel.chat.message</c>) and sent via Helix
/// here — there is no IRC connection.
/// </summary>
public sealed class HelixChatProvider : IChatPlatform
{
    private const string BotProvider = AuthEnums.IntegrationProvider.Twitch + "_bot";
    private const string UserProvider = AuthEnums.IntegrationProvider.Twitch;

    private readonly ITwitchHelixTransport _transport;
    private readonly ITwitchModerationApi _moderation;
    private readonly ITwitchIdentityResolver _identityResolver;
    private readonly IApplicationDbContext _db;
    private readonly IHelixBadgeSendGate _badgeGate;
    private readonly TwitchOptions _options;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly IBotChatSendRefusalReporter _refusals;
    private readonly ILogger<HelixChatProvider> _logger;

    // Bot sender identity resolved PER BROADCASTER — never one process-wide account. On a multi-tenant
    // deployment each channel's send must ride the identity whose token signs THAT channel's send, so the
    // cache is keyed by broadcaster. Scoped lifetime, so it lives for one request/pipeline run and spares
    // repeat sends to the same channel a DB round-trip.
    private readonly Dictionary<Guid, BotSenderIdentity> _senderByBroadcaster = new();

    public string Provider => AuthEnums.Platform.Twitch;

    public HelixChatProvider(
        ITwitchHelixTransport transport,
        ITwitchModerationApi moderation,
        ITwitchIdentityResolver identityResolver,
        IApplicationDbContext db,
        IHelixBadgeSendGate badgeGate,
        IOptions<TwitchOptions> options,
        ILogger<HelixChatProvider> logger,
        IOutboundSanctionAccessor sanctions,
        IBotChatSendRefusalReporter refusals
    )
    {
        _refusals = refusals;
        _transport = transport;
        _moderation = moderation;
        _identityResolver = identityResolver;
        _db = db;
        _badgeGate = badgeGate;
        _options = options.Value;
        _sanctions = sanctions;
        _logger = logger;
    }

    /// <summary>
    /// A fallback basis for the bot SPEAKING. Talking in the channel is what connecting the bot is for, so a
    /// send never needs a separate reason — but it still has to carry one, so an outbound message is
    /// attributable like everything else. Deliberately NOT extended to the coercive operations below: a
    /// timeout or ban must name the rule or the person that called for it, and its callers do.
    /// </summary>
    private IDisposable? Speaking() =>
        _sanctions.Current is null
            ? _sanctions.Begin(OutboundSanction.ChannelConfiguration("chat_send"))
            : null;

    public async Task<bool> SendMessageAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        using IDisposable? sanction = Speaking();
        return await PostChatMessageAsync(broadcasterId, message, null, cancellationToken);
    }

    public async Task<bool> SendMessageAsBroadcasterAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        using IDisposable? sanction = Speaking();
        return await PostChatMessageAsBroadcasterAsync(broadcasterId, message, cancellationToken);
    }

    public async Task<bool> SendReplyAsync(
        Guid broadcasterId,
        string replyToMessageId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        using IDisposable? sanction = Speaking();
        return await PostChatMessageAsync(
            broadcasterId,
            message,
            replyToMessageId,
            cancellationToken
        );
    }

    public async Task<bool> TimeoutUserAsync(
        Guid broadcasterId,
        string userId,
        int durationSeconds,
        string? reason = null,
        CancellationToken cancellationToken = default
    )
    {
        Result<TwitchBanResult> timedOut = await _moderation.TimeoutUserAsync(
            broadcasterId,
            userId,
            durationSeconds,
            reason,
            cancellationToken
        );
        return timedOut.IsSuccess;
    }

    public async Task<bool> BanUserAsync(
        Guid broadcasterId,
        string userId,
        string? reason = null,
        CancellationToken cancellationToken = default
    )
    {
        Result<TwitchBanResult> banned = await _moderation.BanUserAsync(
            broadcasterId,
            userId,
            reason,
            cancellationToken
        );
        return banned.IsSuccess;
    }

    public async Task<ChatUnbanOutcome> UnbanUserAsync(
        Guid broadcasterId,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        Result unbanned = await _moderation.UnbanUserAsync(
            broadcasterId,
            userId,
            cancellationToken
        );
        if (unbanned.IsSuccess)
            return ChatUnbanOutcome.Success;
        return unbanned.ErrorCode == TwitchErrorCodes.NotFound
            ? ChatUnbanOutcome.NotFound
            : ChatUnbanOutcome.Failed;
    }

    public async Task<bool> DeleteMessageAsync(
        Guid broadcasterId,
        string messageId,
        CancellationToken cancellationToken = default
    )
    {
        Result deleted = await _moderation.DeleteChatMessageAsync(
            broadcasterId,
            messageId,
            cancellationToken
        );
        return deleted.IsSuccess;
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Posts a chat message (or reply) as the bot for one tenant. The sender identity is resolved PER
    /// BROADCASTER (never one process-wide account): a shared platform bot rides the app/bot token
    /// (<see cref="TwitchHelixAuth.App"/>); otherwise the channel's OWN owner account is the bot and rides
    /// that channel's broadcaster user token (<see cref="TwitchHelixAuth.User"/>). Either way the body's
    /// <c>sender_id</c> is the SAME account the resolved token belongs to, so Twitch never rejects a send
    /// whose sender doesn't match the signing token. The transport serialises this PascalCase body to
    /// snake_case and omits the null reply id for a plain message.
    /// </summary>
    private async Task<bool> PostChatMessageAsync(
        Guid broadcasterId,
        string message,
        string? replyToMessageId,
        CancellationToken ct
    )
    {
        string? twitchBroadcasterId = await ResolveTwitchChannelIdAsync(broadcasterId, ct);
        if (twitchBroadcasterId is null)
            return false;

        BotSenderIdentity? sender = await ResolveBotSenderAsync(broadcasterId, ct);
        if (sender is null)
        {
            _logger.LogWarning(
                "HelixChatProvider: no bot sender identity for {BroadcasterId}, cannot send message",
                broadcasterId
            );
            return false;
        }

        // Prefer the app-access-token send when the bot has granted `user:bot`: Twitch shows the chatbot badge
        // ONLY for a message sent on an app token (bot `user:bot` + bot-is-mod / broadcaster `channel:bot`),
        // never on a user token. The broadcaster-side half is per CHANNEL: when the broadcaster granted
        // `channel:bot` the send is eligible by grant; otherwise the attempt itself is the only proof the bot
        // is a moderator there — so we try optimistically, but a rejection gates that channel for a while
        // (IHelixBadgeSendGate) instead of paying a doomed extra Helix call on every message. Either way a
        // failed app-token send falls back to the user-token send so the message still goes out — just
        // without the badge.
        bool attemptAppToken =
            sender.CanUseAppToken
            && (sender.ChannelGrantsBotScope || !_badgeGate.IsBlocked(broadcasterId));

        if (attemptAppToken)
        {
            Result appSent = await TrySendAsync(
                broadcasterId,
                twitchBroadcasterId,
                sender,
                message,
                replyToMessageId,
                TwitchHelixAuth.BotApp,
                ct
            );
            if (appSent.IsSuccess)
            {
                _badgeGate.Clear(broadcasterId);
                await _refusals.ReportDeliveredAsync(broadcasterId, ct);
                return true;
            }

            // With `channel:bot` granted a rejection is transient (retry next message); without it the
            // rejection means the bot isn't a moderator there either — gate the channel until the TTL
            // re-proves it, and say exactly what restores the badge.
            if (!sender.ChannelGrantsBotScope)
            {
                _badgeGate.Block(broadcasterId);
                _logger.LogInformation(
                    "HelixChatProvider: badge (app-token) send rejected in {BroadcasterId} — the broadcaster "
                        + "has not granted channel:bot and the bot is not a moderator there. Falling back to the "
                        + "bot's user token (no badge); grant channel:bot or mod the bot to restore it.",
                    broadcasterId
                );
            }
        }

        Result sent = await TrySendAsync(
            broadcasterId,
            twitchBroadcasterId,
            sender,
            message,
            replyToMessageId,
            sender.FallbackAuth,
            ct
        );
        return await ReportOutcomeAsync(broadcasterId, sent, ct);
    }

    /// <summary>
    /// The send is done: a refusal by Twitch (on every token the bot can send with) goes to the channel's
    /// action-required inbox, a success clears an earlier refusal, and any other failure (network, rate limit,
    /// a server error, an expired token) is left alone, because it says nothing about the bot's standing in the
    /// channel.
    /// </summary>
    private async Task<bool> ReportOutcomeAsync(
        Guid broadcasterId,
        Result sent,
        CancellationToken ct
    )
    {
        if (sent.IsSuccess)
            await _refusals.ReportDeliveredAsync(broadcasterId, ct);
        else if (IsRefusal(sent))
        {
            ChannelTwitchBot? bot = await new ChannelTwitchBotResolver(_db).ResolveAsync(
                broadcasterId,
                ct
            );
            await _refusals.ReportRefusedAsync(
                broadcasterId,
                bot?.Username ?? _options.BotUsername,
                ct
            );
        }

        return sent.IsSuccess;
    }

    // Twitch answers 401, not 403, when the bot may not talk in the channel. Only the text tells that apart from
    // a dead token.
    private static bool IsRefusal(Result sent) =>
        sent.ErrorCode == TwitchErrorCodes.Forbidden
        || (
            sent.ErrorCode == TwitchErrorCodes.Unauthorized
            && sent.ErrorDetail?.Contains(
                "required permission in the broadcaster's channel",
                StringComparison.OrdinalIgnoreCase
            ) == true
        );

    /// <summary>
    /// Posts a chat message as the STREAMER'S OWN account — <see cref="OwnerSenderAsync"/> directly,
    /// never <see cref="SharedBotSenderAsync"/>'s dedicated/shared bot — riding that channel's own
    /// broadcaster token (<see cref="TwitchHelixAuth.User"/>). The broadcaster's own sender_id is always
    /// entitled to their own channel's subscriber emotes/badges regardless of whether a separate bot
    /// account exists or is subscribed to render them. No app-token/badge attempt here — the chatbot
    /// badge is a BOT-identity concept and does not apply to a message the streamer sent as themselves.
    /// </summary>
    private async Task<bool> PostChatMessageAsBroadcasterAsync(
        Guid broadcasterId,
        string message,
        CancellationToken ct
    )
    {
        string? twitchBroadcasterId = await ResolveTwitchChannelIdAsync(broadcasterId, ct);
        if (twitchBroadcasterId is null)
            return false;

        BotSenderIdentity? sender = await OwnerSenderAsync(broadcasterId, ct);
        if (sender is null)
        {
            _logger.LogWarning(
                "HelixChatProvider: no broadcaster identity for {BroadcasterId}, cannot send as broadcaster",
                broadcasterId
            );
            return false;
        }

        Result sent = await TrySendAsync(
            broadcasterId,
            twitchBroadcasterId,
            sender,
            message,
            null,
            TwitchHelixAuth.User,
            ct
        );
        return sent.IsSuccess;
    }

    /// <summary>
    /// Posts one chat message on the given <paramref name="auth"/>. The <see cref="TwitchHelixAuth.User"/>
    /// (owner-as-bot) and <see cref="TwitchHelixAuth.ChannelBot"/> (own white-label bot) paths are tenant-scoped —
    /// they ride a token of THIS channel, so the transport needs the tenant to resolve it; the shared-bot
    /// (<c>App</c>) and app-token (<c>BotApp</c>) paths ride a subject-agnostic token, so they carry no tenant.
    /// Returns the failed <see cref="Result"/> on any transport failure (the caller decides whether to retry on a
    /// different token, and whether the failure was Twitch refusing the bot).
    /// </summary>
    private async Task<Result> TrySendAsync(
        Guid broadcasterId,
        string twitchBroadcasterId,
        BotSenderIdentity sender,
        string message,
        string? replyToMessageId,
        TwitchHelixAuth auth,
        CancellationToken ct
    )
    {
        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "chat/messages",
            auth,
            BroadcasterId: auth is TwitchHelixAuth.User or TwitchHelixAuth.ChannelBot
                ? broadcasterId
                : null,
            Body: new
            {
                BroadcasterId = twitchBroadcasterId,
                SenderId = sender.TwitchUserId,
                Message = message,
                ReplyParentMessageId = replyToMessageId,
            },
            Priority: TwitchCallPriority.UserInteractive
        );

        Result result = await _transport.SendAsync(request, ct);
        if (result.IsFailure)
        {
            _logger.LogWarning(
                "HelixChatProvider: {Auth} send to {BroadcasterId} failed: {Error}",
                auth,
                broadcasterId,
                result.ErrorMessage
            );
        }

        return result;
    }

    /// <summary>
    /// Resolves the tenant Guid to the Twitch channel string id. Logs and returns null when the channel
    /// is unknown — the caller skips the Twitch call rather than sending a Guid (the invariant).
    /// </summary>
    private async Task<string?> ResolveTwitchChannelIdAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        string? twitchChannelId = await _identityResolver.GetTwitchChannelIdAsync(
            broadcasterId,
            ct
        );
        if (twitchChannelId is null)
            _logger.LogWarning(
                "HelixChatProvider: no Twitch channel id for tenant {BroadcasterId}, skipping",
                broadcasterId
            );
        return twitchChannelId;
    }

    /// <summary>
    /// Resolves the bot SENDER identity for one broadcaster — the account whose <c>sender_id</c> travels on
    /// the send and whose token signs it. The order mirrors the token resolution
    /// (<see cref="ITwitchTokenResolver.GetBotTokenAsync"/> → <c>GetBroadcasterTokenAsync</c>):
    /// <list type="number">
    ///   <item>THIS channel's own white-label bot (its active custom bot authorization) → rides that bot's
    ///   own token (<see cref="TwitchHelixAuth.ChannelBot"/>);</item>
    ///   <item>else a shared platform bot (<c>twitch_bot</c>, no broadcaster) → rides the app/bot token;</item>
    ///   <item>else THIS channel's OWN owner (<c>twitch</c>, this broadcaster) → the main-account-is-the-bot
    ///   model (onboarding.md), riding that channel's own broadcaster token.</item>
    /// </list>
    /// Keyed by broadcaster (never a single process-wide field), so a multi-tenant deployment never sends
    /// channel B's message as channel A's account. Returns null only on a channel with no usable identity.
    /// </summary>
    private async Task<BotSenderIdentity?> ResolveBotSenderAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (_senderByBroadcaster.TryGetValue(broadcasterId, out BotSenderIdentity? cached))
            return cached;

        BotSenderIdentity? sender =
            await CustomBotSenderAsync(broadcasterId, ct)
            ?? await SharedBotSenderAsync(broadcasterId, ct)
            ?? await OwnerSenderAsync(broadcasterId, ct);

        if (sender is not null)
            _senderByBroadcaster[broadcasterId] = sender;

        return sender;
    }

    /// <summary>
    /// THIS channel's own white-label bot as the bot sender: the connection behind its active custom Twitch
    /// bot authorization, the same row <see cref="ITwitchTokenResolver.GetChannelBotTokenAsync"/> signs with, so
    /// <c>sender_id</c> and the token belong to one account. Null when the channel has no active own bot.
    /// </summary>
    private async Task<BotSenderIdentity?> CustomBotSenderAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var row = await _db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(a => a.BroadcasterId == broadcasterId && a.IsActive && a.DeletedAt == null)
            .Join(_db.BotAccounts.IgnoreQueryFilters(), a => a.BotAccountId, b => b.Id, (_, b) => b)
            .Where(b =>
                b.IsActive
                && b.DeletedAt == null
                && b.Platform == AuthEnums.Platform.Twitch
                && b.IdentityType == AuthEnums.BotIdentityType.Custom
            )
            .Join(
                _db.IntegrationConnections.IgnoreQueryFilters(),
                b => b.ConnectionId,
                c => c.Id,
                (_, c) => c
            )
            .Where(c => c.DeletedAt == null)
            .Select(c => new { c.ProviderAccountId, c.Scopes })
            .FirstOrDefaultAsync(ct);

        if (row is null || string.IsNullOrEmpty(row.ProviderAccountId))
            return null;

        return new(
            TwitchHelixAuth.ChannelBot,
            row.ProviderAccountId,
            HasBotScope(row.Scopes),
            await BroadcasterGrantsChannelBotAsync(broadcasterId, ct)
        );
    }

    /// <summary>
    /// The shared platform bot account as the bot sender (<c>twitch_bot</c>, no broadcaster) — its fallback
    /// send rides the bot's own user token (<see cref="TwitchHelixAuth.App"/>). Null when no shared bot with a
    /// real account id exists. <c>CanUseAppToken</c> is set when the bot granted <c>user:bot</c>, so the send
    /// can ride the badge-bearing app token; <c>ChannelGrantsBotScope</c> carries the broadcaster-side half —
    /// whether THIS channel's broadcaster granted <c>channel:bot</c>.
    /// </summary>
    private async Task<BotSenderIdentity?> SharedBotSenderAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var row = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c => c.Provider == BotProvider && c.BroadcasterId == null && c.DeletedAt == null)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new { c.ProviderAccountId, c.Scopes })
            .FirstOrDefaultAsync(ct);

        if (row is null || string.IsNullOrEmpty(row.ProviderAccountId))
            return null;

        return new(
            TwitchHelixAuth.App,
            row.ProviderAccountId,
            HasBotScope(row.Scopes),
            await BroadcasterGrantsChannelBotAsync(broadcasterId, ct)
        );
    }

    /// <summary>
    /// The channel's OWN owner account as the bot sender (<c>twitch</c>, this broadcaster) — the fallback send
    /// rides the same channel's broadcaster user token (<see cref="TwitchHelixAuth.User"/>), so <c>sender_id</c>
    /// and the token always belong to one account. Scoped strictly to <paramref name="broadcasterId"/>, never
    /// the oldest connection across all tenants. Null when this channel has no owner connection. <c>CanUseAppToken</c>
    /// is set when the owner-as-bot grant carries <c>user:bot</c> (the single-account model still earns the badge).
    /// </summary>
    private async Task<BotSenderIdentity?> OwnerSenderAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var row = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Provider == UserProvider
                && c.BroadcasterId == broadcasterId
                && c.DeletedAt == null
            )
            .OrderBy(c => c.CreatedAt)
            .Select(c => new { c.ProviderAccountId, c.Scopes })
            .FirstOrDefaultAsync(ct);

        return row is null || string.IsNullOrEmpty(row.ProviderAccountId)
            ? null
            : new BotSenderIdentity(
                TwitchHelixAuth.User,
                row.ProviderAccountId,
                HasBotScope(row.Scopes),
                HasChannelBotScope(row.Scopes)
            );
    }

    /// <summary>
    /// The broadcaster-side half of the app-token requirement for one channel: true when THIS channel's
    /// owner connection granted <c>channel:bot</c>. When absent the channel may still be eligible via
    /// bot-is-mod, which only the send attempt itself can prove.
    /// </summary>
    private async Task<bool> BroadcasterGrantsChannelBotAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<string>? scopes = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Provider == UserProvider
                && c.BroadcasterId == broadcasterId
                && c.DeletedAt == null
            )
            .OrderBy(c => c.CreatedAt)
            .Select(c => c.Scopes)
            .FirstOrDefaultAsync(ct);

        return scopes is not null && HasChannelBotScope(scopes);
    }

    /// <summary>True when the sender's granted scope set carries <c>user:bot</c> — the prerequisite for the
    /// app-token (badge) send. The other side (<c>channel:bot</c> / bot-is-mod) is per channel — see
    /// <see cref="BroadcasterGrantsChannelBotAsync"/> and the gate in <see cref="PostChatMessageAsync"/>.</summary>
    private static bool HasBotScope(IEnumerable<string> scopes) =>
        scopes.Contains(TwitchScopes.UserBot, StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the scope set carries the broadcaster-side <c>channel:bot</c> grant.</summary>
    private static bool HasChannelBotScope(IEnumerable<string> scopes) =>
        scopes.Contains(TwitchScopes.ChannelBot, StringComparer.OrdinalIgnoreCase);

    /// <summary>The resolved bot sender for one channel: the fallback token the send rides, the account id on
    /// it, whether the badge-bearing app-token send is available (<c>user:bot</c> granted), and whether this
    /// channel's broadcaster granted <c>channel:bot</c> (the by-grant half of the app-token requirement).</summary>
    private sealed record BotSenderIdentity(
        TwitchHelixAuth FallbackAuth,
        string TwitchUserId,
        bool CanUseAppToken,
        bool ChannelGrantsBotScope
    );
}
