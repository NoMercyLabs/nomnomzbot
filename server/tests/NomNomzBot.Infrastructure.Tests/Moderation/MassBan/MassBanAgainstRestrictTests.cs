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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-233: one moderator bans an account in their own channel, and the request of another moderator only
/// restricts it there. The account goes free with the last of the two, and never for a moment before that.
/// </summary>
public sealed class MassBanAgainstRestrictTests : IDisposable
{
    private const string Contested = "9001";
    private const string Theirs = "5001";
    private const string Target = "1001";
    private const string AlreadyHas = "The status update is not allowed for this user.";

    private static readonly Guid Banner = MassBanTestWorld.Operator;
    private static readonly Guid Restricter = Guid.NewGuid();

    private readonly MassBanTestWorld _world = new();
    private readonly Guid _contestedId;
    private readonly Guid _theirsId;
    private readonly HashSet<string> _banned = [];
    private readonly HashSet<string> _restricted = [];
    private bool _refuseRestrictions;
    private bool _wasHeld;
    private int _freed;

    public MassBanAgainstRestrictTests()
    {
        _contestedId = _world.OwnChannel(Contested, "stoney");
        _theirsId = _world.ServedChannel(Theirs, "other");
        _world
            .Access.ResolveOwnChannelAsync(Restricter.ToString(), Arg.Any<CancellationToken>())
            .Returns(_theirsId);
        TwitchRemembers();
    }

    /// <summary>The ban is a nuke, the restriction is a nuke, the ban came first.</summary>
    public static TheoryData<bool, bool, bool> Requests =>
        new()
        {
            { false, false, true },
            { false, false, false },
            { false, true, true },
            { false, true, false },
            { true, false, true },
            { true, false, false },
            { true, true, true },
            { true, true, false },
        };

    public void Dispose() => _world.Db.Dispose();

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task The_restriction_stays_when_the_ban_goes_first(
        bool banIsNuke,
        bool restrictIsNuke,
        bool banCameFirst
    )
    {
        (Guid ban, Guid restrict) = await PlaceBothAsync(banIsNuke, restrictIsNuke, banCameFirst);

        await TakeBackAsync(Banner, ban, banIsNuke);
        await ReportUnbanAsync();

        _banned.Should().NotContain(Contested);
        _restricted.Should().Contain(Contested);
        _freed.Should().Be(0, "the restriction comes before the unban");

        await TakeBackAsync(Restricter, restrict, restrictIsNuke);

        _banned.Should().NotContain(Contested);
        _restricted.Should().NotContain(Contested);
    }

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task The_ban_stays_when_the_restriction_goes_first_and_frees_the_account_later(
        bool banIsNuke,
        bool restrictIsNuke,
        bool banCameFirst
    )
    {
        (Guid ban, Guid restrict) = await PlaceBothAsync(banIsNuke, restrictIsNuke, banCameFirst);

        await TakeBackAsync(Restricter, restrict, restrictIsNuke);

        _banned.Should().Contain(Contested);

        await TakeBackAsync(Banner, ban, banIsNuke);

        _banned.Should().NotContain(Contested);
        _restricted.Should().NotContain(Contested);
    }

    [Fact]
    public async Task A_list_keeps_its_ban_and_says_why_when_Twitch_refuses_the_restriction()
    {
        (Guid ban, _) = await PlaceBothAsync(false, false, banCameFirst: true);
        _refuseRestrictions = true;

        await TakeBackAsync(Banner, ban, isNuke: false);

        _banned.Should().Contain(Contested);
        MassBanTargetReport report = (await _world.Consent().ListBatchesAsync(Banner))
            .Single(batch => batch.Id == ban)
            .Targets.Single();
        report.Status.Should().Be(MassBanTargetStatus.TakeBackFailed);
        report.Error.Should().Contain("the ban stays").And.Contain(AlreadyHas);

        _refuseRestrictions = false;
        await TakeBackAsync(Banner, ban, isNuke: false);

        _banned.Should().NotContain(Contested);
        _restricted.Should().Contain(Contested);
        _freed.Should().Be(0);
    }

    [Fact]
    public async Task A_nuke_keeps_its_ban_and_logs_why_when_Twitch_refuses_the_restriction()
    {
        (Guid ban, _) = await PlaceBothAsync(true, true, banCameFirst: true);
        _refuseRestrictions = true;

        await TakeBackAsync(Banner, ban, isNuke: true);

        _banned.Should().Contain(Contested);
        _world.NukeLog.Entries.Should().Contain(entry => entry.Message.Contains("the ban stays"));
        (await _world.Db.Records.IgnoreQueryFilters().ToListAsync())
            .Should()
            .ContainSingle(record =>
                record.Data.Contains("\"TakeBackFailed\":true")
                && record.Data.Contains("\"Action\":\"nuke\"")
            );
    }

    [Fact]
    public async Task A_channel_that_left_since_gets_no_restriction()
    {
        (Guid ban, _) = await PlaceBothAsync(false, false, banCameFirst: true);
        Channel contested = await _world.Db.Channels.SingleAsync(row => row.Id == _contestedId);
        contested.AcceptsModeratorMassBans = false;
        await _world.Db.SaveChangesAsync();

        await TakeBackAsync(Banner, ban, isNuke: false);

        _banned.Should().NotContain(Contested);
        _restricted.Should().NotContain(Contested);
    }

    [Fact]
    public async Task A_restriction_by_hand_outlives_both()
    {
        (Guid ban, Guid restrict) = await PlaceBothAsync(false, false, banCameFirst: true);
        _restricted.Add(Contested);
        await _world.ReportRestrictionAsync(_contestedId, Target);

        await TakeBackAsync(Banner, ban, isNuke: false);
        await TakeBackAsync(Restricter, restrict, isNuke: false);

        _banned.Should().NotContain(Contested);
        _restricted.Should().Contain(Contested);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_unban_by_hand_ends_the_note(bool restrictIsNuke)
    {
        await PlaceBothAsync(false, restrictIsNuke, banCameFirst: true);
        _banned.Remove(Contested);
        await ReportUnbanAsync();
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid again = await PlaceAsync(Banner, isNuke: false);

        await TakeBackAsync(Banner, again, isNuke: false);

        _banned.Should().NotContain(Contested);
        _restricted.Should().NotContain(Contested);
    }

    private async Task<(Guid Ban, Guid Restrict)> PlaceBothAsync(
        bool banIsNuke,
        bool restrictIsNuke,
        bool banCameFirst
    )
    {
        Guid ban = banCameFirst switch
        {
            true => await PlaceAsync(Banner, banIsNuke),
            false => Guid.Empty,
        };
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid restrict = await PlaceAsync(Restricter, restrictIsNuke);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        if (!banCameFirst)
            ban = await PlaceAsync(Banner, banIsNuke);
        _banned.Should().Contain(Contested);
        return (ban, restrict);
    }

    private async Task<Guid> PlaceAsync(Guid moderator, bool isNuke)
    {
        Guid own = moderator == Banner ? _contestedId : _theirsId;
        if (isNuke)
        {
            Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsAsync(
                moderator,
                own,
                _world.Nuke(),
                Target
            );
            _world.Db.ChangeTracker.Clear();
            return nuked.Value.Id;
        }
        await _world.RunListAsAsync(moderator, Target);
        return await _world
            .Db.MassBanBatches.Where(batch =>
                batch.OperatorUserId == moderator && batch.ChannelId == own
            )
            .OrderByDescending(batch => batch.RequestedAt)
            .Select(batch => batch.Id)
            .FirstAsync();
    }

    private async Task TakeBackAsync(Guid moderator, Guid requestId, bool isNuke)
    {
        if (!isNuke)
        {
            await _world.TakeListBackAsync(requestId, moderator);
            return;
        }
        Result<NetworkNukeBatchDto> reverted = await _world
            .Nuke()
            .RevertAsync(moderator, requestId);
        reverted.IsSuccess.Should().BeTrue(reverted.ErrorMessage);
        _world.Db.ChangeTracker.Clear();
    }

    // Twitch reports the unban; its report of the restriction can come later or never.
    private async Task ReportUnbanAsync()
    {
        await _world
            .UnbanHandler()
            .HandleAsync(
                new UserUnbannedEvent
                {
                    BroadcasterId = _contestedId,
                    TargetUserId = Target,
                    ModeratorUserId = "mod-1",
                }
            );
        _world.Db.ChangeTracker.Clear();
    }

    // Twitch per channel: a second ban and a second restriction are refused, as its reference says.
    private void TwitchRemembers()
    {
        _world
            .Moderation.BanAsOperatorAsync(default, default!, default!, default, default)
            .ReturnsForAnyArgs(call => Ban(call.ArgAt<string>(1)));
        _world
            .Moderation.BanUserAsync(default, default!, default, default)
            .ReturnsForAnyArgs(call => Ban(TwitchId(call.ArgAt<Guid>(0))));
        _world
            .Moderation.UnbanAsOperatorAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(call => Unban(call.ArgAt<string>(1)));
        _world
            .Moderation.UnbanUserAsync(default, default!, default)
            .ReturnsForAnyArgs(call => Unban(TwitchId(call.ArgAt<Guid>(0))));
        _world
            .Moderation.AddSuspiciousStatusAsOperatorAsync(
                default,
                default!,
                default!,
                default!,
                default
            )
            .ReturnsForAnyArgs(call => Restrict(call.ArgAt<string>(1)));
        _world
            .Moderation.RemoveSuspiciousStatusAsOperatorAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(call =>
            {
                _restricted.Remove(call.ArgAt<string>(1));
                return Result.Success(Flag(call.ArgAt<string>(1), "NO_TREATMENT"));
            });
    }

    private string TwitchId(Guid channelId) => channelId == _contestedId ? Contested : Theirs;

    private Result<TwitchBanResult> Ban(string channel)
    {
        _wasHeld |= channel == Contested;
        return _banned.Add(channel) switch
        {
            true => Result.Success(
                new TwitchBanResult(channel, "mod", Target, DateTimeOffset.UnixEpoch, null)
            ),
            false => Result.Failure<TwitchBanResult>(
                "Twitch request failed (400).",
                TwitchErrorCodes.TwitchError,
                "The user specified in the user_id field is already banned."
            ),
        };
    }

    private Result Unban(string channel)
    {
        _banned.Remove(channel);
        if (_wasHeld && channel == Contested && !_restricted.Contains(Contested))
            _freed++;
        return Result.Success();
    }

    private Result<TwitchSuspiciousUserStatus> Restrict(string channel) =>
        (!_refuseRestrictions && _restricted.Add(channel)) switch
        {
            true => Result.Success(Flag(channel, "RESTRICTED")),
            false => Result.Failure<TwitchSuspiciousUserStatus>(
                "Twitch request failed (400).",
                TwitchErrorCodes.TwitchError,
                AlreadyHas
            ),
        };

    private static TwitchSuspiciousUserStatus Flag(string channel, string status) =>
        new(Target, channel, "mod", DateTimeOffset.UnixEpoch, status, []);
}
