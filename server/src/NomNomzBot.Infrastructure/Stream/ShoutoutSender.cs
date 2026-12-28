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

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Entities;
using NomNomzBot.Infrastructure.Platform;
using Channel = NomNomzBot.Domain.Identity.Entities.Channel;

namespace NomNomzBot.Infrastructure.Stream;

/// <summary>
/// The one place a shoutout is sent: the native Helix call (unless the request skips it), the templated chat
/// announcement and the optional TTS. The pipeline action calls it for an immediate run and the queue worker
/// calls it for a run that waited out Twitch's cooldowns. The announcement waits for a successful native call.
/// </summary>
public sealed class ShoutoutSender : IShoutoutSender
{
    internal const string OfflineText = "Shoutouts only work while the stream is live.";

    private readonly ITwitchChatApi _chat;
    private readonly IChannelRegistry _registry;
    private readonly IApplicationDbContext _db;
    private readonly ITtsDispatchService _tts;
    private readonly TimeProvider _timeProvider;
    private readonly IServiceProvider _services;
    private readonly ILogger<ShoutoutSender> _logger;

    // The invoker reaches the pipeline engine, which reaches the shoutout action and so this sender, so it is
    // resolved on first use instead of being injected.
    public ShoutoutSender(
        ITwitchChatApi chat,
        IChannelRegistry registry,
        IApplicationDbContext db,
        ITtsDispatchService tts,
        TimeProvider timeProvider,
        IServiceProvider services,
        ILogger<ShoutoutSender> logger
    )
    {
        _chat = chat;
        _registry = registry;
        _db = db;
        _tts = tts;
        _timeProvider = timeProvider;
        _services = services;
        _logger = logger;
    }

    public async Task<ShoutoutTemplateSelection> SelectTemplateAsync(
        Guid broadcasterId,
        TwitchUser target,
        string templateOverride,
        CancellationToken cancellationToken
    )
    {
        Guid mainId = await ConfigOwner.ResolveAsync(
            _registry,
            _db,
            broadcasterId,
            cancellationToken
        );
        Channel? channel = await _db
            .Channels.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == mainId, cancellationToken);

        // Old-bot parity: the announcement template is the TARGET's own — each NomNomzBot streamer sets how
        // they want to be announced when shouted out BY ANYONE, not a template the shouting streamer picks
        // for them (ShoutoutQueueService.ExecuteShoutoutAsync read channel?.ShoutoutTemplate off the target's
        // own Channel row). Only a target who is themselves a NomNomzBot streamer has one; a plain Twitch
        // channel with no account here falls through to the shouting streamer's own default.
        Channel? targetChannel = await _db
            .Channels.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TwitchChannelId == target.Id, cancellationToken);

        // The shouting streamer's OWN per-target note (old-bot parity: the legacy bot's Shoutout table,
        // keyed by (channel, shouted user)) — a deliberate personal line written for THIS specific person,
        // regardless of whether they've ever connected to NomNomzBot. Wins over the target's own
        // self-managed template: it is this broadcaster's own choice about how they introduce this
        // specific person, not something another streamer's account setting should override.
        ShoutoutOverride? perTargetOverride = await _db
            .ShoutoutOverrides.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                o =>
                    o.BroadcasterId == mainId
                    && o.TargetTwitchUserId == target.Id
                    && o.DeletedAt == null,
                cancellationToken
            );

        string? chosen = !string.IsNullOrWhiteSpace(templateOverride) switch
        {
            true => templateOverride,
            false => !string.IsNullOrWhiteSpace(perTargetOverride?.MessageTemplate) switch
            {
                true => perTargetOverride.MessageTemplate,
                false => null,
            },
        };

        // The shouting channel's own choice to run a target replaces its reply text, so it also wins over the
        // shouted channel's self-managed template. Only this channel's row is read: another tenant's target
        // never runs here.
        BindingTarget? response = chosen is null ? channel?.GetBindingTarget() : null;

        string? template =
            chosen
            ?? (
                (response is not null) switch
                {
                    true => null,
                    false => !string.IsNullOrWhiteSpace(targetChannel?.ShoutoutTemplate) switch
                    {
                        true => targetChannel.ShoutoutTemplate,
                        false => !string.IsNullOrWhiteSpace(channel?.ShoutoutTemplate) switch
                        {
                            true => channel.ShoutoutTemplate,
                            false => null,
                        },
                    },
                }
            );
        return new(template, PersonalityTone.Normalize(channel?.Personality), response);
    }

    public async Task<ActionResult> SendAsync(
        ShoutoutRequest request,
        CancellationToken cancellationToken
    )
    {
        TwitchUser target = request.Target;
        string rawUserId = target.Id;
        bool replayUncertain = false;
        string? attemptId = null;

        if (request is { SkipNative: false, DeliveryKey: not null })
        {
            attemptId = AttemptId(request.DeliveryKey);
            if (await _db.ChannelEvents.AnyAsync(e => e.Id == attemptId, cancellationToken))
                replayUncertain = true;
            else
            {
                _db.ChannelEvents.Add(
                    new ChannelEvent
                    {
                        Id = attemptId,
                        ChannelId = request.BroadcasterId,
                        Type = "bot.shoutout.native-attempt",
                        Data = JsonSerializer.Serialize(
                            new { toUserId = rawUserId, toDisplayName = target.DisplayName }
                        ),
                        CreatedAt = _timeProvider.GetUtcNow().UtcDateTime,
                    }
                );
                await _db.SaveChangesAsync(cancellationToken);
            }
        }

        // rawUserId is the Twitch id of the channel to shout out. The sub-client resolves this channel's
        // tenant Guid → Twitch id internally and sends the shoutout as its own moderator.
        if (!request.SkipNative && !replayUncertain)
        {
            Result result = await _chat.SendShoutoutAsync(
                request.BroadcasterId,
                rawUserId,
                cancellationToken
            );
            if (result.IsFailure)
            {
                if (attemptId is not null)
                {
                    ChannelEvent? attempt = await _db.ChannelEvents.FindAsync(
                        [attemptId],
                        cancellationToken
                    );
                    if (attempt is not null)
                    {
                        _db.ChannelEvents.Remove(attempt);
                        await _db.SaveChangesAsync(cancellationToken);
                    }
                }
                return NativeFailureOutcome(request.BroadcasterId, result, rawUserId);
            }

            ChannelContext? channelCtx = _registry.Get(request.BroadcasterId);
            if (channelCtx is not null)
            {
                DateTimeOffset now = _timeProvider.GetUtcNow();
                channelCtx.LastGlobalShoutout = now;
                channelCtx.LastShoutoutPerUser[rawUserId] = now;
            }
        }

        // The native Helix shoutout carries no visible text. Post the channel's custom announcement only
        // after the native call succeeds, so a Twitch rate limit never announces an unsent shoutout.
        Channel? channel = await _db
            .Channels.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.BroadcasterId, cancellationToken);

        Result announceResult = await RespondAsync(request, cancellationToken);
        if (announceResult.IsFailure)
            _logger.LogWarning(
                "Shoutout announcement failed for {UserId}: {Error}",
                rawUserId,
                announceResult.ErrorMessage
            );

        if (announceResult.IsSuccess)
            await RecordAsync(
                request,
                replayUncertain ? "replay-uncertain"
                    : request.SkipNative ? "announce-only"
                    : "pipeline",
                cancellationToken
            );

        // TTS is opt-in per invocation (old-bot parity: manual !so speaks it, an automated
        // presence-detection shoutout stays silent by simply never passing tts:true) and best-effort — a
        // synthesis/dispatch failure never fails the shoutout itself. The announcement is the bot's own text, so
        // it speaks in the channel's one bot voice (the default TtsSpeaker.Bot); the target is only the
        // attribution on the request, never the voice. A raid speaks by default (old-bot parity); an explicit tts:false still wins.
        if (
            announceResult.IsSuccess
            && request is { Speak: true, Response: null }
            && channel is not null
        )
        {
            Result<TtsDispatchOutcome> speakResult = await _tts.RequestSpeakAsync(
                SpeakRequest(
                    request.BroadcasterId,
                    channel.OwnerUserId,
                    target.Id,
                    target.DisplayName,
                    target.Login,
                    request.Announcement
                ),
                cancellationToken
            );
            if (speakResult.IsFailure)
                _logger.LogWarning(
                    "Shoutout TTS failed for {UserId}: {Error}",
                    rawUserId,
                    speakResult.ErrorMessage
                );
        }

        if (announceResult.IsFailure)
        {
            string failure =
                $"the shoutout announcement for {rawUserId} was not posted: {announceResult.ErrorMessage}";
            return IsTransient(announceResult.ErrorCode) switch
            {
                true => ActionResult.RetryableFailure(failure),
                false => ActionResult.Failure(failure),
            };
        }
        return ActionResult.Success(
            replayUncertain ? "announced (native outcome unconfirmed)"
            : request.SkipNative ? "announced (per-user cooldown)"
            : $"shoutout sent to {rawUserId}"
        );
    }

    // The channel's reply: the target it chose to run, else the announcement text.
    private async Task<Result> RespondAsync(
        ShoutoutRequest request,
        CancellationToken cancellationToken
    )
    {
        if (request.Response is not null)
            return await RunResponseAsync(request, cancellationToken);

        if (string.IsNullOrEmpty(request.Announcement))
            return Result.Success();

        return await _chat.SendAnnouncementAsync(
            request.BroadcasterId,
            request.Announcement,
            color: null,
            cancellationToken
        );
    }

    /// <summary>Runs the target the channel chose instead of a reply text, with the shoutout's variables. A failed
    /// run is permanent: the native shoutout already went out, so a retry would send it twice.</summary>
    private async Task<Result> RunResponseAsync(
        ShoutoutRequest request,
        CancellationToken cancellationToken
    )
    {
        ICommandInvoker invoker = _services.GetRequiredService<ICommandInvoker>();
        Result<InvocationOutcome> run = await invoker.InvokeAsync(
            request.BroadcasterId,
            request.Response!,
            new(
                UserId: null,
                DisplayName: null,
                Args: string.Empty,
                TriggerSource: "shoutout",
                Variables: request.ResponseVariables
            ),
            cancellationToken
        );
        return run.IsFailure ? Result.Failure(run.ErrorMessage, run.ErrorCode) : Result.Success();
    }

    /// <summary>The spoken form of a shoutout announcement, in the channel's one bot voice. The sender and a
    /// dashboard replay build it the same way, so a replay sounds like the original.</summary>
    internal static TtsSpeakRequest SpeakRequest(
        Guid broadcasterId,
        Guid ownerUserId,
        string targetTwitchId,
        string targetDisplayName,
        string targetLogin,
        string announcement
    ) =>
        new(
            BroadcasterId: broadcasterId,
            RequestedByUserId: ownerUserId,
            RequestedByTwitchUserId: targetTwitchId,
            RequestedByDisplayName: targetDisplayName,
            Text: ChatMentionName.ToSpoken(announcement, targetDisplayName, targetLogin),
            VoiceIdOverride: null,
            BitsAmount: 0,
            CommunityStanding: "broadcaster",
            SourceMessageId: null,
            StreamId: null,
            Speaker: TtsSpeaker.Bot,
            SpokenNames: [targetDisplayName, targetLogin],
            AlreadyPaid: true
        );

    // The row keeps what viewers saw (announcement text, who it named, whether it was spoken), so a dashboard
    // replay can show the same again without calling Twitch.
    private async Task RecordAsync(
        ShoutoutRequest request,
        string source,
        CancellationToken cancellationToken
    )
    {
        _db.ChannelEvents.Add(
            new ChannelEvent
            {
                Id = Guid.CreateVersion7().ToString(),
                ChannelId = request.BroadcasterId,
                Type = "bot.shoutout.sent",
                Data = JsonSerializer.Serialize(
                    new ShoutoutSentRecord(
                        request.Target.Id,
                        source,
                        request.Announcement,
                        request.Target.DisplayName,
                        request.Target.Login,
                        request.Speak
                    )
                ),
                CreatedAt = _timeProvider.GetUtcNow().UtcDateTime,
            }
        );
        await _db.SaveChangesAsync(cancellationToken);
    }

    // Twitch refuses a shoutout from an offline channel with a plain error, so an offline channel says why.
    private ActionResult NativeFailureOutcome(Guid broadcasterId, Result native, string rawUserId)
    {
        if (
            native.ErrorCode == TwitchErrorCodes.TwitchError
            && _registry.Get(broadcasterId) is { IsLive: false }
        )
            return ActionResult.Failure(OfflineText);

        string failure = $"the native shoutout for {rawUserId} was not sent: {native.ErrorMessage}";
        return IsTransient(native.ErrorCode) switch
        {
            true => ActionResult.RetryableFailure(failure),
            false => ActionResult.Failure(failure),
        };
    }

    internal static string DeliveryKey(
        Guid broadcasterId,
        string targetId,
        DateTimeOffset queuedAt
    ) => $"{broadcasterId:N}:{targetId}:{queuedAt.UtcTicks}";

    internal static string AttemptId(string deliveryKey)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(deliveryKey));
        return "so-try-" + Convert.ToHexString(hash.AsSpan(0, 16));
    }

    // A rate limit or a dropped connection passes by itself; a missing scope or token never does.
    private static bool IsTransient(string? errorCode) =>
        errorCode is TwitchErrorCodes.RateLimited or TwitchErrorCodes.Transport;

    /// <summary>Resolves a whole-value <c>{key}</c> reference against the pipeline's variable bag; a value
    /// that isn't wholly wrapped in braces passes through unchanged.</summary>
    internal static string ResolveVariable(
        string value,
        IReadOnlyDictionary<string, string> variables
    )
    {
        if (!value.StartsWith('{') || !value.EndsWith('}'))
            return value;
        variables.TryGetValue(value[1..^1], out string? resolved);
        return resolved ?? string.Empty;
    }
}
