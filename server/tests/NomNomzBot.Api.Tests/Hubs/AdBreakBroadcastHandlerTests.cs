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

using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Domain.Platform;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves <see cref="AdBreakBeganBroadcastHandler"/> forwards a starting ad break to dashboard clients, including
/// the manual-break requester fields when present — this event had no handler of any kind before this slice.
/// </summary>
public sealed class AdBreakBroadcastHandlerTests
{
    [Fact]
    public async Task HandleAsync_ManualBreak_MapsRequesterAndDuration_AsAdBreakBeginChannelEvent()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        AdBreakBeganBroadcastHandler handler = new(notifier);
        Guid channel = Guid.CreateVersion7();
        DateTimeOffset startedAt = new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero);

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                DurationSeconds = 180,
                IsAutomatic = false,
                StartedAt = startedAt,
                RequesterUserId = "mod-1",
                RequesterDisplayName = "ModName",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "ad_break_begin",
                Arg.Is<object>(data =>
                    data is AdBreakBeganAlertDto
                    && ((AdBreakBeganAlertDto)data).DurationSeconds == 180
                    && ((AdBreakBeganAlertDto)data).IsAutomatic == false
                    && ((AdBreakBeganAlertDto)data).StartedAt == startedAt
                    && ((AdBreakBeganAlertDto)data).RequesterUserId == "mod-1"
                    && ((AdBreakBeganAlertDto)data).RequesterDisplayName == "ModName"
                ),
                Arg.Any<CancellationToken>(),
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task HandleAsync_AutomaticBreak_MapsNullRequester()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        AdBreakBeganBroadcastHandler handler = new(notifier);
        Guid channel = Guid.CreateVersion7();

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                DurationSeconds = 90,
                IsAutomatic = true,
                StartedAt = DateTimeOffset.UtcNow,
                RequesterUserId = null,
                RequesterDisplayName = null,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "ad_break_begin",
                Arg.Is<object>(data =>
                    data is AdBreakBeganAlertDto
                    && ((AdBreakBeganAlertDto)data).IsAutomatic == true
                    && ((AdBreakBeganAlertDto)data).RequesterUserId == null
                    && ((AdBreakBeganAlertDto)data).RequesterDisplayName == null
                ),
                Arg.Any<CancellationToken>(),
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task HandleAsync_PlatformSentinelChannel_DoesNotNotify()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        AdBreakBeganBroadcastHandler handler = new(notifier);

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Guid.Empty,
                DurationSeconds = 60,
                IsAutomatic = true,
                StartedAt = DateTimeOffset.UtcNow,
            }
        );

        await notifier
            .DidNotReceive()
            .NotifyChannelAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>(),
                source: Arg.Any<IDomainEvent?>()
            );
    }
}
