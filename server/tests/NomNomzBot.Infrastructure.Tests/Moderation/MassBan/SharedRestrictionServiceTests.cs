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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-222: a channel sees which accounts a shared ban list or a network nuke restricted there, and can lift one.
/// A restriction the channel placed itself is not on this list.
/// </summary>
public sealed class SharedRestrictionServiceTests : IDisposable
{
    private const string Channel = "5001";
    private const string Listed = "1001";
    private const string Nuked = "1002";
    private const string Other = "1003";
    private const string New = "1004";

    private readonly MassBanTestWorld _world = new();
    private readonly ITwitchUsersApi _twitchUsers = Substitute.For<ITwitchUsersApi>();
    private readonly Guid _channelId;
    private readonly Guid _neighborId;

    public SharedRestrictionServiceTests()
    {
        _world.OwnChannel("9001", "stoney");
        _channelId = _world.ServedChannel(Channel, "opted_in");
        _neighborId = _world.ServedChannel("5002", "neighbor", accepts: false);
        _world.Db.Users.Add(
            new User
            {
                Id = MassBanTestWorld.Operator,
                TwitchUserId = "9001",
                Username = "stoney",
                UsernameNormalized = "stoney",
                DisplayName = "Stoney",
            }
        );
        _world.Db.SaveChanges();
        _world.Db.ChangeTracker.Clear();
        // Twitch knows one of the accounts; the others are gone there.
        _twitchUsers
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Result.Success<IReadOnlyList<TwitchUser>>([
                    .. call.Arg<IReadOnlyList<string>>()
                        .Where(userId => userId == Nuked)
                        .Select(TwitchAnswer),
                ])
            );
    }

    public void Dispose() => _world.Db.Dispose();

    [Fact]
    public async Task A_list_and_a_nuke_both_show_with_who_asked_and_when_newest_first()
    {
        DateTime listedAt = Now;
        await _world.RunListAsync(Listed);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        DateTime nukedAt = Now;
        await NukeAsync();

        (await RowsAsync(_channelId))
            .Should()
            .Equal(
                new SharedRestrictionDto(Nuked, "Troll", "Stoney", nukedAt),
                new SharedRestrictionDto(Listed, null, "Stoney", listedAt)
            );
    }

    [Fact]
    public async Task Another_channel_never_sees_the_rows_although_it_restricted_the_same_accounts()
    {
        await _world.RunListAsync(Listed);
        await NukeAsync();
        await RestrictedOnTwitchAsync(_neighborId, Listed);
        await RestrictedOnTwitchAsync(_neighborId, Nuked);

        (await RowsAsync(_neighborId)).Should().BeEmpty();
        (await RowsAsync(_channelId)).Should().HaveCount(2);
    }

    [Fact]
    public async Task The_answer_holds_no_reason()
    {
        await _world.RunListAsync(Listed);
        await NukeAsync();

        string answer = JsonSerializer.Serialize(await RowsAsync(_channelId));

        using JsonDocument rows = JsonDocument.Parse(answer);
        rows.RootElement.GetArrayLength().Should().Be(2);
        rows.RootElement[0]
            .EnumerateObject()
            .Select(property => property.Name)
            .Should()
            .Equal("TwitchUserId", "DisplayName", "RequestedBy", "RequestedAt");
        answer
            .Should()
            .NotContain(MassBanTestActions.ListReason)
            .And.NotContain(MassBanTestActions.NukeReason);
    }

    [Fact]
    public async Task An_account_the_channel_restricted_before_the_list_came_does_not_show()
    {
        await RestrictedOnTwitchAsync(_channelId, Listed);

        await _world.RunListAsync(Listed, Other);

        (await RowsAsync(_channelId)).Select(row => row.TwitchUserId).Should().Equal(Other);
    }

    [Fact]
    public async Task An_account_the_channel_restricted_before_the_list_came_stays_its_own_when_the_list_is_deleted()
    {
        await RestrictedOnTwitchAsync(_channelId, Listed);
        await _world.RunListAsync(Listed, Other);
        await RestrictedOnTwitchAsync(_channelId, Other);

        await _world.TrimAfterAsync(days: 91);

        (await _world.Db.MassBanBatches.CountAsync()).Should().Be(0);
        (await FlaggedAsync()).Should().BeEquivalentTo(Listed, Other);
        (await RowsAsync(_channelId)).Select(row => row.TwitchUserId).Should().Equal(Other);
    }

    [Fact]
    public async Task An_account_of_a_deleted_list_still_shows_without_who_asked()
    {
        await _world.RunListAsync(Listed);
        await RestrictedOnTwitchAsync(_channelId, Listed);

        await _world.TrimAfterAsync(days: 91);

        (await _world.Db.MassBanBatches.CountAsync()).Should().Be(0);
        (await RowsAsync(_channelId))
            .Should()
            .Equal(new SharedRestrictionDto(Listed, null, null, null));
    }

    [Fact]
    public async Task An_account_of_a_deleted_nuke_still_shows_without_who_asked()
    {
        await NukeAsync();

        await _world.TrimAfterAsync(days: 91);

        (await _world.Db.NetworkNukeBatches.CountAsync()).Should().Be(0);
        (await RowsAsync(_channelId))
            .Should()
            .Equal(new SharedRestrictionDto(Nuked, "Troll", null, null));
    }

    [Fact]
    public async Task A_restriction_by_hand_after_a_nuke_was_taken_back_stays_the_channels_own()
    {
        NetworkNukeService nuke = _world.Nuke();
        Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsync(nuke, Nuked);
        await nuke.RevertAsync(MassBanTestWorld.Operator, nuked.Value.Id);
        await RestrictedOnTwitchAsync(_channelId, Nuked);

        (await RowsAsync(_channelId)).Should().BeEmpty();
        await _world.TrimAfterAsync(days: 91);
        (await RowsAsync(_channelId)).Should().BeEmpty();
    }

    [Fact]
    public async Task An_account_that_Twitch_refused_to_free_still_shows_after_its_nuke_was_taken_back()
    {
        DateTime nukedAt = Now;
        NetworkNukeService nuke = _world.Nuke();
        Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsync(nuke, Nuked);
        await RestrictedOnTwitchAsync(_channelId, Nuked);
        RefuseLift(Nuked);

        Result<NetworkNukeBatchDto> reverted = await nuke.RevertAsync(
            MassBanTestWorld.Operator,
            nuked.Value.Id
        );

        reverted.Value.Status.Should().Be(NetworkNukeStatus.Reverted);
        (await RowsAsync(_channelId))
            .Should()
            .Equal(new SharedRestrictionDto(Nuked, "Troll", "Stoney", nukedAt));
        await _world.TrimAfterAsync(days: 91);
        (await _world.Db.NetworkNukeBatches.CountAsync()).Should().Be(0);
        (await RowsAsync(_channelId))
            .Should()
            .Equal(new SharedRestrictionDto(Nuked, "Troll", null, null));
    }

    [Fact]
    public async Task An_account_the_channel_restricted_before_a_nuke_came_does_not_show()
    {
        await RestrictedOnTwitchAsync(_channelId, Nuked);

        await NukeAsync();

        (await RowsAsync(_channelId)).Should().BeEmpty();
        await _world.TrimAfterAsync(days: 91);
        (await _world.Db.NetworkNukeBatches.CountAsync()).Should().Be(0);
        (await FlaggedAsync()).Should().Equal(Nuked);
        (await RowsAsync(_channelId)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_restriction_by_hand_after_the_channel_lifted_the_one_of_a_nuke_stays_its_own(
        bool takeBackWasRefused
    )
    {
        NetworkNukeService nuke = _world.Nuke();
        Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsync(nuke, Nuked);
        await RestrictedOnTwitchAsync(_channelId, Nuked);
        if (takeBackWasRefused)
        {
            RefuseLift(Nuked);
            await nuke.RevertAsync(MassBanTestWorld.Operator, nuked.Value.Id);
        }
        (await RowsAsync(_channelId)).Should().ContainSingle();

        await _world.ReportLiftAsync(_channelId, Nuked);
        await RestrictedOnTwitchAsync(_channelId, Nuked);

        (await RowsAsync(_channelId)).Should().BeEmpty();
        (await RememberedAsync()).Should().Equal(Nuked);
        if (takeBackWasRefused)
            return;
        await nuke.RevertAsync(MassBanTestWorld.Operator, nuked.Value.Id);
        await LiftCallsAsync(Nuked, times: 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_younger_list_takes_over_the_account_when_the_older_request_is_deleted(
        bool olderIsNuke
    )
    {
        if (olderIsNuke)
            await NukeAsync();
        else
            await _world.RunListAsync(Nuked);
        await RestrictedOnTwitchAsync(_channelId, Nuked);
        _world.Clock.Advance(TimeSpan.FromDays(50));
        DateTime youngerAt = Now;
        // A list that holds nobody new is not made, so this one names another account too.
        await _world.RunListAsync(Nuked, Other);

        await _world.TrimAfterAsync(days: 41);
        (await RowsAsync(_channelId))
            .Should()
            .Equal(
                new SharedRestrictionDto(Nuked, "Troll", "Stoney", youngerAt),
                new SharedRestrictionDto(Other, null, "Stoney", youngerAt)
            );

        await _world.TrimAfterAsync(days: 50);
        (await RowsAsync(_channelId))
            .Should()
            .Equal(new SharedRestrictionDto(Nuked, "Troll", null, null));
    }

    [Fact]
    public async Task A_nuke_that_ends_leaves_a_restriction_the_channel_placed_before_an_older_list()
    {
        await RestrictedOnTwitchAsync(_channelId, Nuked);
        await _world.RunListAsync(Nuked);
        _world.Clock.Advance(TimeSpan.FromDays(1));
        await NukeAsync();
        // The list outlives the nuke, because it finished later.
        MassBanBatch list = await _world.Db.MassBanBatches.SingleAsync(batch =>
            batch.ChannelTwitchId == Channel
        );
        list.CompletedAt = Now.AddDays(30);
        await _world.Db.SaveChangesAsync();

        await _world.TrimAfterAsync(days: 91);

        (await _world.Db.NetworkNukeBatches.CountAsync()).Should().Be(0);
        (await RowsAsync(_channelId)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(Listed)]
    [InlineData(Nuked)]
    public async Task A_lift_frees_the_account_on_Twitch_and_the_next_list_leaves_it_alone(
        string account
    )
    {
        await _world.RunListAsync(Listed, Other);
        await RestrictedOnTwitchAsync(_channelId, Listed);
        await NukeAsync();

        Result lifted = await LiftAsync(account);

        lifted.IsSuccess.Should().BeTrue(lifted.ErrorMessage);
        await LiftCallsAsync(account, times: 1);
        (await FlaggedAsync()).Should().NotContain(account).And.HaveCount(1);
        (await RowsAsync(_channelId))
            .Select(row => row.TwitchUserId)
            .Should()
            .BeEquivalentTo(new[] { Listed, Nuked, Other }.Except([account]));
        (await RememberedAsync()).Should().Equal(account);

        _world.Moderation.ClearReceivedCalls();
        _world.Clock.Advance(TimeSpan.FromHours(1));
        await _world.RunListAsync(account, Other, New);
        await _world.RestrictCallsAsync(Channel, account, times: 0);
        await _world.RestrictCallsAsync(Channel, Other, times: 0); // the first list holds this one
        await _world.RestrictCallsAsync(Channel, New, times: 1);
    }

    [Fact]
    public async Task A_refusal_by_Twitch_changes_nothing()
    {
        await _world.RunListAsync(Listed);
        await RestrictedOnTwitchAsync(_channelId, Listed);
        IReadOnlyList<SharedRestrictionDto> before = await RowsAsync(_channelId);
        RefuseLift(Listed);

        Result lifted = await LiftAsync(Listed);

        lifted.IsFailure.Should().BeTrue();
        lifted.ErrorMessage.Should().Be("Twitch request failed (403).");
        before.Should().ContainSingle();
        (await RowsAsync(_channelId)).Should().Equal(before);
        (await FlaggedAsync()).Should().Equal(Listed);
        (await RememberedAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task An_account_the_channel_restricted_itself_cannot_be_lifted_here()
    {
        await RestrictedOnTwitchAsync(_channelId, Other);

        Result lifted = await LiftAsync(Other);

        lifted.ErrorCode.Should().Be("NOT_FOUND");
        await LiftCallsAsync(Other, times: 0);
        (await FlaggedAsync()).Should().Equal(Other);
    }

    private DateTime Now => _world.Clock.GetUtcNow().UtcDateTime;

    private SharedRestrictionService Service() =>
        new(
            _world.Db,
            new ModerationService(
                _world.Db,
                _world.Moderation,
                _world.Moderators,
                Substitute.For<IChannelRegistry>(),
                _world.Clock,
                NullLogger<ModerationService>.Instance,
                new RecordingEventBus(),
                Substitute.For<IChannelPlatformModerator>(),
                _world.Flags()
            ),
            _twitchUsers
        );

    private async Task<IReadOnlyList<SharedRestrictionDto>> RowsAsync(Guid channelId)
    {
        Result<PagedList<SharedRestrictionDto>> page = await Service()
            .ListAsync(channelId, new PaginationParams());
        page.Value.TotalCount.Should().Be(page.Value.Items.Count);
        return page.Value.Items;
    }

    private async Task<Result> LiftAsync(string account)
    {
        Result lifted = await Service().LiftAsync(_channelId, MassBanTestWorld.Operator, account);
        _world.Db.ChangeTracker.Clear();
        return lifted;
    }

    private async Task NukeAsync()
    {
        await _world.RunNukeAsync(_world.Nuke(), Nuked);
        await RestrictedOnTwitchAsync(_channelId, Nuked);
    }

    private Task RestrictedOnTwitchAsync(Guid channelId, string account) =>
        _world.ReportRestrictionAsync(channelId, account);

    private void RefuseLift(string account) =>
        _world
            .Moderation.RemoveSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                Channel,
                account,
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<TwitchSuspiciousUserStatus>(
                    "Twitch request failed (403).",
                    "FORBIDDEN",
                    "Not a moderator."
                )
            );

    private Task LiftCallsAsync(string account, int times) =>
        _world
            .Moderation.Received(times)
            .RemoveSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                Channel,
                account,
                Arg.Any<CancellationToken>()
            );

    private Task<List<string>> FlaggedAsync() =>
        _world
            .Db.ChannelLowTrustStatuses.AsNoTracking()
            .Select(flag => flag.TwitchUserId)
            .ToListAsync();

    private Task<List<string>> RememberedAsync() =>
        _world
            .Db.Records.AsNoTracking()
            .Where(record =>
                record.BroadcasterId == _channelId
                && record.RecordType == MassBanLiftedAccounts.RecordType
            )
            .Select(record => record.UserId)
            .ToListAsync();

    private static TwitchUser TwitchAnswer(string userId) =>
        new(
            userId,
            Login: "troll",
            DisplayName: "Troll",
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );
}
