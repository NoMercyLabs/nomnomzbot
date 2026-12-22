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

using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>
/// Feeds the moderation review queue (moderation.md J.1) from AutoMod's own hold/resolve events — the backend
/// half of S066's "a mod approves a held message from the dashboard". A hold enqueues a pending row; an update
/// closes it when Twitch reports the message was resolved OUTSIDE this dashboard (another moderator, or Twitch
/// auto-expiry) — a dashboard-initiated resolve already closes its own row directly in
/// <see cref="IModerationQueueService.ResolveAsync"/> and does not re-enter here.
/// </summary>
public sealed class AutoModMessageHeldQueueHandler(
    IModerationQueueService queue,
    SpamDefenseRunner spamDefense,
    ITwitchModerationApi twitch
) : IEventHandler<AutoModMessageHeldEvent>
{
    public async Task HandleAsync(AutoModMessageHeldEvent @event, CancellationToken ct = default)
    {
        // An AutoMod hold is still viewer text. When the spam defence acts on the sender, the held line is
        // denied on Twitch too, and a moderator has nothing left to review.
        SpamEnforcementOutcome? enforcement = await spamDefense.RunAsync(
            new SpamSubject(
                @event.BroadcasterId,
                AuthEnums.Platform.Twitch,
                @event.MessageId,
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.Text,
                IsBroadcaster: false,
                IsModerator: false,
                IsVip: false,
                IsSubscriber: false
            ),
            ct
        );
        if (enforcement is { TimedOutAccount: true })
        {
            await twitch.ManageHeldAutoModMessageAsync(
                @event.BroadcasterId,
                @event.MessageId,
                approve: false,
                ct
            );
            return;
        }

        await queue.EnqueueHeldMessageAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.UserId,
            @event.UserDisplayName,
            @event.Text,
            @event.Category,
            ct
        );
    }
}

/// <summary>
/// Hands a line the bot dropped while it was held to the command path and the history once a moderator
/// approves it. A line the bot never dropped, or one another path claimed first, is left alone.
/// </summary>
public sealed class HeldChatLineReplayHandler(HeldChatLineLedger ledger, IEventBus eventBus)
    : IEventHandler<HeldChatLineApprovedEvent>
{
    public async Task HandleAsync(HeldChatLineApprovedEvent @event, CancellationToken ct = default)
    {
        ChatMessageReceivedEvent? line = ledger.Claim(@event.BroadcasterId, @event.MessageId);
        if (line is null)
            return;

        await eventBus.PublishAsync(HeldChatLineReplayedEvent.Of(line), ct);
    }
}

public sealed class AutoModMessageUpdatedQueueHandler(IModerationQueueService queue)
    : IEventHandler<AutoModMessageUpdatedEvent>
{
    public Task HandleAsync(AutoModMessageUpdatedEvent @event, CancellationToken ct = default) =>
        queue.ApplyExternalResolutionAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.Status,
            ct,
            @event.ModeratorDisplayName switch
            {
                "" => null,
                string name => name,
            }
        );
}

public sealed class ChatUserMessageHeldQueueHandler(
    IModerationQueueService queue,
    SpamDefenseRunner spamDefense
) : IEventHandler<ChatUserMessageHeldEvent>
{
    public async Task HandleAsync(ChatUserMessageHeldEvent @event, CancellationToken ct = default)
    {
        // A held line is still viewer text. When the spam defence bans or times out the sender, a moderator
        // has nothing left to review, so the queue skips it (same choice as the suspicious-user message).
        SpamEnforcementOutcome? enforcement = await spamDefense.RunAsync(
            new SpamSubject(
                @event.BroadcasterId,
                AuthEnums.Platform.Twitch,
                @event.MessageId,
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName,
                @event.Text,
                IsBroadcaster: false,
                IsModerator: false,
                IsVip: false,
                IsSubscriber: false
            ),
            ct
        );
        if (enforcement is { TimedOutAccount: true })
            return;

        await queue.EnqueueHeldMessageAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.UserId,
            @event.UserDisplayName,
            @event.Text,
            "channel_chat",
            ct
        );
    }
}

public sealed class ChatUserMessageUpdatedQueueHandler(IModerationQueueService queue)
    : IEventHandler<ChatUserMessageUpdatedEvent>
{
    public async Task HandleAsync(
        ChatUserMessageUpdatedEvent @event,
        CancellationToken ct = default
    )
    {
        await queue.EnqueueHeldMessageAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.UserId,
            @event.UserDisplayName,
            @event.Text,
            "channel_chat",
            ct
        );
        await queue.ApplyExternalResolutionAsync(
            @event.BroadcasterId,
            @event.MessageId,
            @event.Status,
            ct
        );
    }
}
