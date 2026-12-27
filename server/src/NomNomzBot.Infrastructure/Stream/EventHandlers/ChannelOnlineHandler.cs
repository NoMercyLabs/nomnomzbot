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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Stream.EventHandlers;

/// <summary>
/// Updates Channel.IsLive = true, refreshes title/game, and creates a Stream record
/// when a stream comes online via EventSub stream.online.
/// Also resets per-session ChannelContext state (chatters, shoutout cooldowns) and runs the
/// operator's configured <c>stream.online</c> event response through the shared executor.
/// stream.online EventSub does not include title/game — these are fetched from Helix.
/// The live state is recorded in every channel, so the moderators of a channel that did not onboard see it live;
/// the configured response acts, so it runs only in an onboarded channel.
/// </summary>
public sealed class ChannelOnlineHandler
    : IEventHandler<ChannelOnlineEvent>,
        IOnboardingExemptHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IChannelRegistry _registry;
    private readonly IActionRequiredChangeNotifier _inbox;
    private readonly IShoutoutQueue _shoutoutQueue;
    private readonly IChannelOnboardingGate _onboardingGate;
    private readonly ILogger<ChannelOnlineHandler> _logger;

    public ChannelOnlineHandler(
        IServiceScopeFactory scopeFactory,
        IChannelRegistry registry,
        IActionRequiredChangeNotifier inbox,
        IShoutoutQueue shoutoutQueue,
        IChannelOnboardingGate onboardingGate,
        ILogger<ChannelOnlineHandler> logger
    )
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _inbox = inbox;
        _shoutoutQueue = shoutoutQueue;
        _onboardingGate = onboardingGate;
        _logger = logger;
    }

    public async Task HandleAsync(
        ChannelOnlineEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        Guid broadcasterId = @event.BroadcasterId;
        if (broadcasterId == Guid.Empty)
            return;

        // The shoutout queue lives for one stream session (old-bot parity): nothing waits across a live edge.
        await _shoutoutQueue.ClearAsync(broadcasterId, cancellationToken);

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        Channel? channel = await db.Channels.FindAsync([broadcasterId], cancellationToken);
        if (channel is null)
        {
            _logger.LogWarning(
                "ChannelOnlineEvent received for unknown channel {BroadcasterId}",
                broadcasterId
            );
            return;
        }

        // stream.online EventSub payload has no title/game — fetch from Helix if empty
        string title = @event.StreamTitle;
        string gameName = @event.GameName;
        if (string.IsNullOrEmpty(title) && @event.Provider == AuthEnums.Platform.Twitch)
        {
            ITwitchStreamsApi streams =
                scope.ServiceProvider.GetRequiredService<ITwitchStreamsApi>();
            Result<TwitchStream> streamResult = await streams.GetStreamAsync(
                broadcasterId,
                cancellationToken
            );
            if (streamResult.IsSuccess)
            {
                title = streamResult.Value.Title;
                gameName = streamResult.Value.GameName;
            }
        }

        channel.IsLive = true;
        if (!string.IsNullOrEmpty(title))
            channel.Title = title;
        if (!string.IsNullOrEmpty(gameName))
            channel.GameName = gameName;

        // Backstop: if a previous Stream row for this channel is still open (its own stream.offline was
        // missed — e.g. a process restart mid-delivery, and the poll reconciler hasn't run yet either), close
        // it now rather than leaving it open forever. An open-ended Stream row makes ILiveWindowResolver treat
        // every future instant as still "inside" it, so the next viewer activity — even much later — folds
        // the whole gap into watch time (the root cause of the 2026-08-27 watch-time inflation bug). Folded
        // into the SaveChangesAsync below rather than a separate ExecuteUpdateAsync — there is normally at
        // most one stale row, so a tracked read-modify-write costs nothing extra here.
        // A stale row closes only at a provable end (the last chat of its window, which stops at this
        // stream's start); with no chat it stays open rather than getting an invented length. The channel's
        // stored title now belongs to the new stream, so no text is backfilled onto the old row.
        await StreamRowReconciler.CloseOpenStreamsAsync(
            db,
            channel,
            @event.StartedAt,
            cancellationToken,
            backfillText: false
        );

        // The same go-live can arrive twice (a redelivery, a restart, two instances during a deploy). A stream
        // with this start that is stored already is the same stream: it goes on, no second row is made.
        Domain.Stream.Entities.Stream? known = await StreamRowReconciler.FindByStartAsync(
            db,
            broadcasterId,
            @event.StartedAt,
            cancellationToken
        );
        if (known is null)
        {
            Domain.Stream.Entities.Stream stream = new()
            {
                Id = StreamRowReconciler.IdFor(broadcasterId, @event.StartedAt),
                ChannelId = broadcasterId,
                Title = title,
                GameName = gameName,
                StartedAt = @event.StartedAt,
            };
            db.Streams.Add(stream);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Another instance stored this stream first: both make the same id, so the insert is refused.
                db.Entry(stream).State = EntityState.Detached;
                known = await StreamRowReconciler.FindByStartAsync(
                    db,
                    broadcasterId,
                    @event.StartedAt,
                    cancellationToken
                );
                if (known is null)
                    throw;
            }
        }
        if (known is not null)
        {
            known.EndedAt = null;
            StreamRowReconciler.BackfillMetadata(known, channel);
            await db.SaveChangesAsync(cancellationToken);
        }
        string streamId = known?.Id ?? StreamRowReconciler.IdFor(broadcasterId, @event.StartedAt);
        _inbox.NotifyChanged(broadcasterId);

        // Reset per-session in-memory state and populate live tracking.
        // GetOrCreateAsync ensures the channel is in the registry even after an eviction window.
        ChannelContext channelCtx = await _registry.GetOrCreateAsync(
            broadcasterId,
            channel.TwitchChannelId ?? broadcasterId.ToString(),
            channel.Name,
            cancellationToken
        );
        channelCtx.IsLive = true;
        channelCtx.CurrentStreamId = streamId;
        channelCtx.WentLiveAt = @event.StartedAt;
        channelCtx.LastStreamStartedAt = null;
        channelCtx.CurrentTitle = title;
        channelCtx.CurrentGame = gameName;
        // The session of a stream that is stored already goes on: nobody is new again, nothing is announced twice.
        if (known is not null)
            return;
        channelCtx.SessionChatters.Clear();
        channelCtx.LastShoutoutPerUser.Clear();
        channelCtx.LastManualShoutoutAnnouncementPerUser.Clear();
        channelCtx.LastGlobalShoutout = null;
        scope
            .ServiceProvider.GetService<ISongRequestQueueStore>()
            ?.ResetStreamRequests(broadcasterId.ToString());

        _logger.LogInformation(
            "Channel {BroadcasterId} is now LIVE: {Title} playing {Game}",
            broadcasterId,
            @event.StreamTitle,
            @event.GameName
        );

        if (await _onboardingGate.IsClosedAsync(broadcasterId, cancellationToken))
            return;

        // The operator's configured "stream.online" response (the row the event-responses page edits) —
        // through the shared executor, like every other trigger source.
        IEventResponseExecutor executor =
            scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
        await executor.ExecuteAsync(
            broadcasterId,
            "stream.online",
            userId: null,
            userDisplayName: @event.BroadcasterDisplayName,
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["broadcaster"] = @event.BroadcasterDisplayName,
                ["title"] = title,
                ["game"] = gameName,
            },
            cancellationToken
        );
    }
}
