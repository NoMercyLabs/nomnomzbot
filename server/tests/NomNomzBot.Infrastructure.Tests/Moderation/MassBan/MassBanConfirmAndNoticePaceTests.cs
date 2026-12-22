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
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-MOD-04: the server wants the confirmed count of accounts before a mass ban (a missing or changed count is
/// refused with nothing queued), any size runs after the confirm, and the notices of one sweep go out at the chat
/// rate limit instead of all at once.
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
        await world
            .Chat.DidNotReceiveWithAnyArgs()
            .SendMessageAsync(default, default!, default);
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
    public async Task Two_hundred_notices_in_a_raid_go_out_at_the_chat_rate_limit_not_at_once()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        for (int n = 0; n < 199; n++)
            world.ServedChannel($"c{n}", $"channel{n}");

        List<DateTimeOffset> sentAt = [];
        world
            .Chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                lock (sentAt)
                    sentAt.Add(world.Clock.GetUtcNow());
                return true;
            });

        Task<Result<MassBanSweepResult>> sweep = world
            .Consent()
            .RequestAsync(MassBanTestWorld.Operator, "Stoney", Accounts(2), NoScope);
        for (int step = 0; step < 2000 && !sweep.IsCompleted; step++)
        {
            await Task.Delay(1);
            world.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        sweep.IsCompleted.Should().BeTrue("the pace delays must end once time passes");
        (await sweep).IsSuccess.Should().BeTrue();
        sentAt.Should().HaveCount(200);
        foreach (DateTimeOffset start in sentAt)
            sentAt
                .Count(at => at >= start && at < start.AddSeconds(30))
                .Should()
                .BeLessThanOrEqualTo(20, "Twitch lets a bot send 20 chat messages per 30 seconds");
    }
}
