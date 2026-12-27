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

using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;

/// <summary>
/// The Helix "Chat" sub-client (twitch-helix.md §3.2). Pure Helix I/O: it resolves the tenant
/// <see cref="Guid"/> to a Twitch channel id, pre-checks the required scope, builds a
/// <see cref="TwitchHelixRequest"/>, and maps the response through <see cref="ITwitchHelixTransport"/>.
/// It deliberately holds no database or event-bus dependency — mirroring Twitch state into local tables
/// and raising domain events is a separate responsibility owned by the consuming services, which keeps
/// every sub-client thin, uniform, and testable purely at the HTTP seam.
///
/// The moderator-scoped endpoints require both <c>broadcaster_id</c> and <c>moderator_id</c>. The tenant
/// moderates their own channel with their own token, so the single resolved Twitch id is sent for both.
/// Announcements and shoutouts are the exception: they go out as the bot moderator when its grant holds the
/// scope, and fall back to the broadcaster otherwise.
/// </summary>
public sealed class TwitchChatApi(
    ITwitchHelixTransport transport,
    ITwitchIdentityResolver identity,
    ITwitchTokenResolver tokens,
    ITwitchBotIdentity botIdentity,
    IBotChannelAccessReader channelAccess
) : ITwitchChatApi
{
    /// <summary>Twitch accepts at most 100 <c>user_id</c> values on Get User Chat Color.</summary>
    private const int MaxChatColorUserIds = 100;

    [RequiresTwitchScope(TwitchScopes.ModeratorManageAnnouncements)]
    public async Task<Result> SendAnnouncementAsync(
        Guid broadcasterId,
        string message,
        string? color,
        CancellationToken ct = default
    )
    {
        Result welcome = await RequireWelcomeAsync(broadcasterId, ct);
        if (welcome.IsFailure)
            return welcome;

        Result<ModeratorSigner> signer = await ResolveSignerAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageAnnouncements,
            ct
        );
        if (signer.IsFailure)
            return signer;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "chat/announcements",
            signer.Value.Auth,
            broadcasterId,
            Query:
            [
                new("broadcaster_id", channel.Value),
                new("moderator_id", signer.Value.ModeratorId ?? channel.Value),
            ],
            Body: new SendAnnouncementBody(message, color),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageShoutouts)]
    public async Task<Result> SendShoutoutAsync(
        Guid broadcasterId,
        string toTwitchBroadcasterId,
        CancellationToken ct = default
    )
    {
        Result welcome = await RequireWelcomeAsync(broadcasterId, ct);
        if (welcome.IsFailure)
            return welcome;

        Result<ModeratorSigner> signer = await ResolveSignerAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageShoutouts,
            ct
        );
        if (signer.IsFailure)
            return signer;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "chat/shoutouts",
            signer.Value.Auth,
            broadcasterId,
            Query:
            [
                new("from_broadcaster_id", channel.Value),
                new("to_broadcaster_id", toTwitchBroadcasterId),
                new("moderator_id", signer.Value.ModeratorId ?? channel.Value),
            ],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    /// <summary>
    /// Announcements and shoutouts do not cross the chat router, so they stop here in a channel that banned or
    /// disconnected the bot: Twitch can only refuse them.
    /// </summary>
    private async Task<Result> RequireWelcomeAsync(Guid broadcasterId, CancellationToken ct)
    {
        BotChannelAccess access = await channelAccess.ReadAsync(broadcasterId, ct);
        if (access.HasLeft)
            return Result.Failure("The bot left this channel.", TwitchErrorCodes.Forbidden);

        return access.IsBotSilenced switch
        {
            true => Result.Failure(
                "The channel banned or disconnected the bot.",
                TwitchErrorCodes.Forbidden
            ),
            false => Result.Success(),
        };
    }

    public async Task<Result<TwitchChatSettings>> GetChatSettingsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchChatSettings>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "chat/settings",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)]
        );

        return await transport.GetSingleAsync<TwitchChatSettings>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageChatSettings)]
    public async Task<Result<TwitchChatSettings>> UpdateChatSettingsAsync(
        Guid broadcasterId,
        UpdateChatSettingsRequest request,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageChatSettings,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchChatSettings>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchChatSettings>(default!);

        TwitchHelixRequest helixRequest = new(
            HttpMethod.Patch,
            "chat/settings",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: request,
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchChatSettings>(helixRequest, ct);
    }

    public async Task<Result<TwitchUserChatColor>> GetUserChatColorAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<string> user = await ResolveAsync(broadcasterId, ct);
        if (user.IsFailure)
            return user.WithValue<TwitchUserChatColor>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "chat/color",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("user_id", user.Value)]
        );

        return await transport.GetSingleAsync<TwitchUserChatColor>(request, ct);
    }

    public async Task<Result<IReadOnlyList<TwitchUserChatColor>>> GetUserChatColorsAsync(
        IReadOnlyList<string> twitchUserIds,
        CancellationToken ct = default
    )
    {
        List<TwitchUserChatColor> colors = [];

        foreach (string[] batch in twitchUserIds.Distinct().Chunk(MaxChatColorUserIds))
        {
            TwitchHelixRequest request = new(
                HttpMethod.Get,
                "chat/color",
                TwitchHelixAuth.App,
                Query: [.. batch.Select(id => new KeyValuePair<string, string>("user_id", id))]
            );

            Result<IReadOnlyList<TwitchUserChatColor>> page =
                await transport.GetListAsync<TwitchUserChatColor>(request, ct);
            if (page.IsFailure)
                return page;

            colors.AddRange(page.Value);
        }

        return Result.Success<IReadOnlyList<TwitchUserChatColor>>(colors);
    }

    [RequiresTwitchScope(TwitchScopes.UserManageChatColor)]
    public async Task<Result> UpdateUserChatColorAsync(
        Guid broadcasterId,
        string color,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(broadcasterId, TwitchScopes.UserManageChatColor, ct);
        if (scope.IsFailure)
            return scope;

        Result<string> user = await ResolveAsync(broadcasterId, ct);
        if (user.IsFailure)
            return user;

        TwitchHelixRequest request = new(
            HttpMethod.Put,
            "chat/color",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("user_id", user.Value), new("color", color)],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    public async Task<Result<TwitchPinnedChatMessage>> GetPinnedMessagesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPinnedChatMessage>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Get,
            "chat/pinned_messages",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value)]
        );

        return await transport.GetSingleAsync<TwitchPinnedChatMessage>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageChatMessages)]
    public async Task<Result<TwitchPinnedChatMessage>> PinMessageAsync(
        Guid broadcasterId,
        string messageId,
        int? durationSeconds,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageChatMessages,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchPinnedChatMessage>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPinnedChatMessage>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "chat/pinned_messages",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new PinMessageBody(messageId, durationSeconds),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchPinnedChatMessage>(request, ct);
    }

    [RequiresTwitchScope(TwitchScopes.ModeratorManageChatMessages)]
    public async Task<Result<TwitchPinnedChatMessage>> UpdatePinnedMessageAsync(
        Guid broadcasterId,
        int? durationSeconds,
        CancellationToken ct = default
    )
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageChatMessages,
            ct
        );
        if (scope.IsFailure)
            return scope.WithValue<TwitchPinnedChatMessage>(default!);

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel.WithValue<TwitchPinnedChatMessage>(default!);

        TwitchHelixRequest request = new(
            HttpMethod.Patch,
            "chat/pinned_messages",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Body: new UpdatePinnedMessageBody(durationSeconds),
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendWithResultAsync<TwitchPinnedChatMessage>(request, ct);
    }

    public async Task<Result> UnpinMessageAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        Result scope = await RequireScopeAsync(
            broadcasterId,
            TwitchScopes.ModeratorManageChatMessages,
            ct
        );
        if (scope.IsFailure)
            return scope;

        Result<string> channel = await ResolveAsync(broadcasterId, ct);
        if (channel.IsFailure)
            return channel;

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "chat/pinned_messages",
            TwitchHelixAuth.User,
            broadcasterId,
            Query: [new("broadcaster_id", channel.Value), new("moderator_id", channel.Value)],
            Priority: TwitchCallPriority.UserInteractive
        );

        return await transport.SendAsync(request, ct);
    }

    /// <summary>Resolves the tenant Guid to its Twitch channel id, or <c>not_found</c> when unknown locally.</summary>
    private async Task<Result<string>> ResolveAsync(Guid broadcasterId, CancellationToken ct)
    {
        string? channelId = await identity.GetTwitchChannelIdAsync(broadcasterId, ct);
        return (channelId is null) switch
        {
            true => Result.Failure<string>(
                "Channel is not known locally.",
                TwitchErrorCodes.NotFound
            ),
            false => Result.Success(channelId),
        };
    }

    /// <summary>Who signs a moderator-scoped call: the bot (its own user id) or the broadcaster (id null).</summary>
    private sealed record ModeratorSigner(TwitchHelixAuth Auth, string? ModeratorId);

    /// <summary>
    /// The bot signs when its grant holds <paramref name="scope"/> and a platform bot id exists. Otherwise the
    /// broadcaster signs, as before; the bot-side scope gap is reported by the token resolver's own check.
    /// Where the streamer did not pick the platform bot it never signs, because chat sees who signed.
    /// </summary>
    private async Task<Result<ModeratorSigner>> ResolveSignerAsync(
        Guid broadcasterId,
        string scope,
        CancellationToken ct
    )
    {
        bool botHoldsScope =
            await tokens.SharedBotSpeaksAsync(broadcasterId, ct)
            && await tokens.HasBotScopeAsync(broadcasterId, scope, ct);
        string? botId = botHoldsScope ? await botIdentity.GetBotTwitchUserIdAsync(ct) : null;
        if (botId is not null)
            return Result.Success(new ModeratorSigner(TwitchHelixAuth.App, botId));

        Result broadcasterScope = await RequireScopeAsync(broadcasterId, scope, ct);
        return broadcasterScope.IsFailure switch
        {
            true => broadcasterScope.WithValue<ModeratorSigner>(default!),
            false => Result.Success(new ModeratorSigner(TwitchHelixAuth.User, null)),
        };
    }

    /// <summary>Pre-checks a required user-token scope, short-circuiting with <c>missing_scope</c> when absent.</summary>
    private async Task<Result> RequireScopeAsync(
        Guid broadcasterId,
        string scope,
        CancellationToken ct
    )
    {
        bool granted = await tokens.HasScopeAsync(broadcasterId, scope, ct);
        return granted switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"Missing required scope '{scope}'.",
                TwitchErrorCodes.MissingScope
            ),
        };
    }

    // ── Request body envelopes ──
    // These mirror the exact JSON the Helix chat endpoints expect; the transport's naming policy emits
    // them as snake_case, so the property names below are the camelCase originals of the wire fields. They
    // are private because they are pure transport shapes — never part of the public contract surface.

    /// <summary>Send Chat Announcement body — the announcement text and an optional color tint (omitted ⇒ default).</summary>
    private sealed record SendAnnouncementBody(string Message, string? Color);

    /// <summary>Pin Chat Message body — the message to pin and an optional pin duration in seconds.</summary>
    private sealed record PinMessageBody(string MessageId, int? DurationSeconds);

    /// <summary>Update Pinned Chat Message body — the new pin duration in seconds (omitted ⇒ unchanged).</summary>
    private sealed record UpdatePinnedMessageBody(int? DurationSeconds);
}
