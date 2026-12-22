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

using FluentAssertions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.Events;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves a review-queue change reaches the moderators' chat feed live: a held item arrives with who, what and
/// why, a resolution arrives with who did it, and only the moderation class (never a viewer) receives it.
/// </summary>
public sealed class ModerationQueueItemChangedBroadcastHandlerTests
{
    private static readonly DateTime HeldAt = new(2026, 12, 22, 20, 15, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AHeldItem_ReachesTheChatFeed_AsTheQueueItemShape()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        ModerationQueueItemChangedBroadcastHandler handler = new(notifier);
        Guid channel = Guid.CreateVersion7();
        Guid item = Guid.CreateVersion7();

        await handler.HandleAsync(
            new ModerationQueueItemChangedEvent
            {
                BroadcasterId = channel,
                ItemId = item,
                Source = "automod",
                Status = "pending",
                TargetTwitchUserId = "9001",
                TargetUsername = "MrDeamonWolf",
                Message = "held for a good reason",
                Category = "aggression",
                HeldAt = HeldAt,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                ModerationQueueItemChangedBroadcastHandler.Method,
                Arg.Is<ModerationQueueItemDto>(dto =>
                    dto.Id == item
                    && dto.Source == "automod"
                    && dto.Status == "pending"
                    && dto.TargetTwitchUserId == "9001"
                    && dto.TargetUsernameSnapshot == "MrDeamonWolf"
                    && dto.MessageContentSnapshot == "held for a good reason"
                    && dto.AutoModCategory == "aggression"
                    && dto.CreatedAt == HeldAt
                    && dto.ResolvedByName == null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AResolution_ReachesTheChatFeed_WithWhoDidIt()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        ModerationQueueItemChangedBroadcastHandler handler = new(notifier);
        Guid channel = Guid.CreateVersion7();
        DateTime resolvedAt = HeldAt.AddMinutes(1);

        await handler.HandleAsync(
            new ModerationQueueItemChangedEvent
            {
                BroadcasterId = channel,
                ItemId = Guid.CreateVersion7(),
                Source = "automod",
                Status = "denied",
                Category = "aggression",
                HeldAt = HeldAt,
                ResolvedAt = resolvedAt,
                ResolvedByName = "ModHere",
                ResolutionAction = "denied",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                ModerationQueueItemChangedBroadcastHandler.Method,
                Arg.Is<ModerationQueueItemDto>(dto =>
                    dto.Status == "denied"
                    && dto.ResolvedByName == "ModHere"
                    && dto.ResolvedAt == resolvedAt
                    && dto.ResolutionAction == "denied"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void TheQueueItemPush_GoesToTheModerationClassOnly()
    {
        DashboardEventClasses
            .ClassForChannelEvent(ModerationQueueItemChangedBroadcastHandler.Method)
            .Should()
            .Be(DashboardEventClasses.Moderation);
    }
}
