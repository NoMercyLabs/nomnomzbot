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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-221: one press takes a whole shared ban list back in every channel, lifts only what that list did, and
/// keeps what the platform refused with its reason.
/// </summary>
public sealed class MassBanTakeBackTests
{
    private const string Own = "9001";
    private const string Other = "5001";
    private const string BannedBefore = "1001";
    private const string Refused = "1002";
    private const string Listed = "1003";
    private const string NewHere = "1004";

    [Fact]
    public async Task One_press_lifts_what_the_list_did_and_keeps_an_older_ban_and_the_refusal()
    {
        MassBanTestWorld world = new();
        world.OwnChannel(Own, "stoney");
        world.ServedChannel(Other, "opted_in");
        world
            .Moderation.BanAsOperatorAsync(
                Arg.Any<Guid>(),
                Own,
                BannedBefore,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<TwitchBanResult>(
                    "Twitch request failed (400).",
                    TwitchErrorCodes.TwitchError,
                    "The user specified in the user_id field is already banned."
                )
            );
        world
            .Moderation.UnbanAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        world
            .Moderation.RemoveSuspiciousStatusAsOperatorAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                call.ArgAt<string>(2) switch
                {
                    Refused => Result.Failure<TwitchSuspiciousUserStatus>(
                        "Twitch request failed (403).",
                        "FORBIDDEN",
                        "Not a moderator."
                    ),
                    _ => Result.Success<TwitchSuspiciousUserStatus>(null!),
                }
            );
        await world
            .Consent()
            .RequestAsync(
                MassBanTestWorld.Operator,
                "Stoney",
                [new(BannedBefore, "storm"), new(Refused, "storm"), new(Listed, "storm")],
                new MassBanScope([], [])
            );
        for (int pass = 0; pass < 3; pass++)
            await world.Executor().RunAsync(maxBans: 50);
        Guid anyBatch = await world.Db.MassBanBatches.Select(batch => batch.Id).FirstAsync();

        Result<MassBanTakeBackDto> stranger = await world
            .TakeBack()
            .RequestAsync(Guid.NewGuid(), anyBatch);
        Result<MassBanTakeBackDto> pressed = await world
            .TakeBack()
            .RequestAsync(MassBanTestWorld.Operator, anyBatch);
        for (int pass = 0; pass < 3; pass++)
            await world.TakeBack().RunAsync(maxAccounts: 50);

        stranger.ErrorCode.Should().Be("NOT_FOUND");
        pressed.Value.Should().Be(new MassBanTakeBackDto(Channels: 2, 5, Stopped: 0, Kept: 1));
        await world
            .Moderation.DidNotReceive()
            .UnbanAsOperatorAsync(Arg.Any<Guid>(), Own, BannedBefore, Arg.Any<CancellationToken>());
        List<MassBanBatch> batches = await world
            .Db.MassBanBatches.Include(batch => batch.Targets)
            .ToListAsync();
        batches
            .Single(batch => batch.ChannelTwitchId == Own)
            .Targets.Where(target => target.Banned)
            .Select(target => target.TwitchUserId)
            .Should()
            .Equal(BannedBefore);
        MassBanBatchTarget left = batches
            .Single(batch => batch.ChannelTwitchId == Other)
            .Targets.Single(target => target.Banned);
        left.TwitchUserId.Should().Be(Refused);
        left.Error.Should().Contain("Not a moderator.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_ban_goes_with_the_last_list_that_holds_it(bool firstIsDeleted)
    {
        MassBanTestWorld world = new();
        Guid ownId = world.OwnChannel(Own, "stoney");
        HashSet<string> banned = world.RememberBans();
        Guid first = await BanListAsync(world, Listed);
        BanSeen(world, ownId, Listed);
        world.Clock.Advance(TimeSpan.FromDays(50));
        // A list that holds nobody new is not made, so this one names another account too.
        Guid second = await BanListAsync(world, Listed, NewHere);

        if (firstIsDeleted)
            await world.TrimAfterAsync(days: 41);
        else
            await world.TakeListBackAsync(first);
        banned.Should().BeEquivalentTo(Listed, NewHere);

        await world.TakeListBackAsync(second);
        banned.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_ban_by_hand_stays_when_the_last_list_that_met_it_is_taken_back(
        bool bannedBeforeTheFirstList
    )
    {
        MassBanTestWorld world = new();
        Guid ownId = world.OwnChannel(Own, "stoney");
        HashSet<string> banned = world.RememberBans();
        if (bannedBeforeTheFirstList)
        {
            banned.Add(Listed);
            BanSeen(world, ownId, Listed);
            world.Clock.Advance(TimeSpan.FromMinutes(1));
        }
        await BanListAsync(world, Listed, BannedBefore);
        world.Clock.Advance(TimeSpan.FromDays(10));
        // The moderator freed the account and banned it again; the report of the unban was lost.
        if (!bannedBeforeTheFirstList)
            BanSeen(world, ownId, Listed);
        world.Clock.Advance(TimeSpan.FromDays(40));
        Guid second = await BanListAsync(world, Listed, NewHere);

        await world.TrimAfterAsync(days: 41);
        await world.TakeListBackAsync(second);

        banned.Should().BeEquivalentTo(Listed, BannedBefore);
    }

    private static async Task<Guid> BanListAsync(MassBanTestWorld world, params string[] accounts)
    {
        await world.RunListAsync(accounts);
        return await world
            .Db.MassBanBatches.OrderByDescending(batch => batch.RequestedAt)
            .Select(batch => batch.Id)
            .FirstAsync();
    }

    // Twitch reports every ban with an event; this is what the bot keeps of it.
    private static void BanSeen(MassBanTestWorld world, Guid channelId, string account) =>
        world.AddBanHistory(channelId, account, ModerationHistoryEntryKinds.Ban, minutesAgo: 0);
}
