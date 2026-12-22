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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-MOD-04: the server wants the confirmed count of accounts before a mass ban (a missing or changed count is
/// refused with nothing queued), any size runs after the confirm, and the notices leave the request: the sweep
/// answers at once and the background sends them at the chat rate limit.
/// </summary>
public sealed class MassBanConfirmAndNoticePaceTests
{
    private static readonly MassBanScope NoScope = new([], []);

    private static MassBanTarget[] Accounts(int count) =>
        [.. Enumerable.Range(1, count).Select(n => new MassBanTarget($"{2000 + n}", "raid"))];

    [Fact]
    public async Task A_batch_without_the_confirmed_count_is_refused_and_nothing_is_queued()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestConfirmedAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                Accounts(3),
                NoScope,
                confirmedCount: null
            );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await world.Db.MassBanBatches.CountAsync()).Should().Be(0);
        await world.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task A_batch_whose_count_changed_since_the_confirm_is_refused_and_nothing_is_queued()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestConfirmedAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                Accounts(4),
                NoScope,
                confirmedCount: 3
            );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("CONFLICT");
        (await world.Db.MassBanBatches.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_moderator_runs_a_large_batch_once_the_count_is_confirmed()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        MassBanTarget[] accounts =
        [
            .. Accounts(500),
            new("2001", "the same account listed twice counts once"),
        ];

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestConfirmedAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                accounts,
                NoScope,
                confirmedCount: 500
            );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        MassBanBatch batch = await world.Db.MassBanBatches.Include(b => b.Targets).SingleAsync();
        batch.Targets.Should().HaveCount(500);
        result.Value.Channels.Single().Accounts.Should().Be(500);
    }

    [Fact]
    public async Task A_sweep_over_two_hundred_channels_answers_at_once_and_sends_no_notice_in_the_request()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        for (int n = 0; n < 199; n++)
            world.ServedChannel($"c{n}", $"channel{n}");

        Result<MassBanSweepResult> result = await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Accounts(2), NoScope);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Channels.Should().HaveCount(200);
        (await world.Db.MassBanBatches.CountAsync()).Should().Be(200);
        (await world.Db.MassBanBatches.CountAsync(b => b.NoticeSentAt != null))
            .Should()
            .Be(0, "the notices wait for the background worker");
        await world.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }

    [Fact]
    public async Task The_background_sends_two_hundred_notices_at_twenty_per_thirty_seconds()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        for (int n = 0; n < 199; n++)
            world.ServedChannel($"c{n}", $"channel{n}");
        await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Accounts(2), NoScope);

        List<DateTimeOffset> sentAt = [];
        world
            .Chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                sentAt.Add(world.Clock.GetUtcNow());
                return true;
            });

        int firstTick = await world.SendNoticesAsync();
        for (int tick = 0; tick < 200 && sentAt.Count < 200; tick++)
        {
            world.Clock.Advance(TimeSpan.FromSeconds(5));
            await world.SendNoticesAsync();
        }

        firstTick.Should().Be(20, "one window holds twenty notices");
        sentAt.Should().HaveCount(200);
        for (int n = 20; n < sentAt.Count; n++)
            (sentAt[n] - sentAt[n - 20])
                .Should()
                .BeGreaterThanOrEqualTo(
                    TimeSpan.FromSeconds(30),
                    "twenty notices already left inside the 30 seconds before notice " + n
                );
        (await world.Db.MassBanBatches.CountAsync(b => b.NoticeSentAt != null))
            .Should()
            .Be(200, "every sent notice is stamped on its batch");
    }

    [Fact]
    public async Task A_notice_the_chat_refuses_is_not_stamped_and_does_not_use_a_slot()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        world.Chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        await world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Accounts(2), NoScope);

        (await world.SendNoticesAsync()).Should().Be(0);

        (await world.Db.MassBanBatches.SingleAsync()).NoticeSentAt.Should().BeNull();
        world.Chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        (await world.SendNoticesAsync()).Should().Be(1, "the refused notice is tried again");
    }
}
