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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-237: the bot undoes a ban of its own while a list or a nuke of a moderator still covers the account. The
/// undo is written down, and the account stays banned or restricted until that request is taken back too.
/// </summary>
public sealed class OwnBanUndoTests : IDisposable
{
    private const string Contested = "9001";
    private const string Target = "1001";
    private const string StillFree = "1002";

    private static readonly Guid Banner = MassBanTestWorld.Operator;
    private static readonly Guid Restricter = Guid.NewGuid();
    private static readonly Guid Reviewer = Guid.NewGuid();

    private readonly MassBanTestWorld _world = new();
    private readonly ITwitchUsersApi _twitchUsers = Substitute.For<ITwitchUsersApi>();
    private readonly IChannelPlatformModerator _otherPlatforms =
        Substitute.For<IChannelPlatformModerator>();
    private readonly IActingModeratorResolverService _signer =
        Substitute.For<IActingModeratorResolverService>();
    private readonly Guid _contestedId;
    private readonly Guid _theirsId;
    private readonly HashSet<string> _banned;
    private readonly HashSet<(string ChannelTwitchId, string Account)> _restricted;
    private int _freed;
    private CampaignRestorationOutcome _campaign = new([], []);

    public OwnBanUndoTests()
    {
        _contestedId = _world.OwnChannel(Contested, "stoney");
        _theirsId = _world.ServedChannel("5001", "other");
        _world
            .Access.ResolveOwnChannelAsync(Restricter.ToString(), Arg.Any<CancellationToken>())
            .Returns(_theirsId);
        _banned = _world.RememberBans();
        _restricted = _world.RememberRestrictions();
        CountUnbansOfAnUnrestrictedAccount();
        _signer
            .ResolveAsync(_contestedId, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ActingModerator(Banner, Contested)));
        _twitchUsers
            .UnblockUserAsync(default, default!, default)
            .ReturnsForAnyArgs(Result.Success());
        _otherPlatforms
            .UnbanAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(Result.Success());
    }

    public enum Place
    {
        NetworkBlock,
        Campaign,
        SpamCatch,
        FollowBots,
        TrustDesk,
    }

    public static TheoryData<Place, bool> Requests
    {
        get
        {
            TheoryData<Place, bool> requests = [];
            foreach (Place place in Enum.GetValues<Place>())
            {
                requests.Add(place, false);
                requests.Add(place, true);
            }
            return requests;
        }
    }

    public void Dispose() => _world.Db.Dispose();

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task An_account_that_a_later_ban_covers_stays_banned_until_that_goes(
        Place place,
        bool isNuke
    )
    {
        Guid ours = await PlaceOwnBanAsync(place);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid theirs = await PlaceBanRequestAsync(isNuke);
        _world.Clock.Advance(TimeSpan.FromHours(1));

        Result undone = await UndoAsync(place, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().Contain(Target);
        _freed.Should().Be(0);
        await ShouldBeRecordedAsHeldAsync(place, ours);

        await _world.TakeRequestBackAsync(Banner, theirs, isNuke);

        _banned.Should().NotContain(Target, "nothing covers the account now");
    }

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task An_account_that_a_restriction_covers_is_restricted_before_the_unban(
        Place place,
        bool isNuke
    )
    {
        Guid theirs = await _world.PlaceRequestAsync(Restricter, _theirsId, isNuke, Target);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid ours = await PlaceOwnBanAsync(place);
        // Twitch does not say that a restriction outlives a ban, so here it does not.
        _restricted.Clear();
        _world.Clock.Advance(TimeSpan.FromHours(1));

        Result undone = await UndoAsync(place, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().NotContain(Target);
        _restricted.Should().Contain((Contested, Target));
        _freed.Should().Be(0, "the restriction comes before the unban");

        await _world.TakeRequestBackAsync(Restricter, theirs, isNuke);

        _restricted.Should().NotContain((Contested, Target));
    }

    [Theory]
    [InlineData(Place.NetworkBlock)]
    [InlineData(Place.Campaign)]
    [InlineData(Place.SpamCatch)]
    [InlineData(Place.FollowBots)]
    [InlineData(Place.TrustDesk)]
    public async Task An_account_that_nothing_covers_goes_free(Place place)
    {
        Guid ours = await PlaceOwnBanAsync(place);

        Result undone = await UndoAsync(place, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().NotContain(Target);
        _restricted.Should().BeEmpty();
        (await RecordsAsync("ban_kept")).Should().BeEmpty();
        (await RecordsAsync("\"HeldByOther\":\"")).Should().BeEmpty();
    }

    [Fact]
    public async Task A_refused_restriction_keeps_the_ban_and_leaves_the_catch_open()
    {
        await _world.PlaceRequestAsync(Restricter, _theirsId, isNuke: false, Target);
        Guid ours = await PlaceOwnBanAsync(Place.SpamCatch);
        _world
            .Moderation.AddSuspiciousStatusAsOperatorAsync(
                default,
                default!,
                default!,
                default!,
                default
            )
            .ReturnsForAnyArgs(
                Result.Failure<TwitchSuspiciousUserStatus>(
                    "Twitch request failed (403).",
                    TwitchErrorCodes.TwitchError
                )
            );

        Result undone = await UndoAsync(Place.SpamCatch, ours);

        undone.IsFailure.Should().BeTrue();
        undone.ErrorMessage.Should().Contain("the ban stays");
        _banned.Should().Contain(Target);
        (await _world.Db.SpamDetections.SingleAsync()).OverturnedAt.Should().BeNull();
    }

    // Trap a: Twitch accepts a ban over a timeout, so that ban is the list's own and keeps its own moment.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_ban_over_our_timeout_stays_and_still_goes_with_its_request(bool isNuke)
    {
        Guid ours = await PlaceOwnTimeoutAsync();
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid theirs = await PlaceBanRequestAsync(isNuke);
        // Twitch reports the ban of the request.
        _world.AddBanHistory(_contestedId, Target, ModerationHistoryEntryKinds.Ban, minutesAgo: 0);
        _world.Clock.Advance(TimeSpan.FromHours(1));

        Result undone = await UndoAsync(Place.SpamCatch, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().Contain(Target);

        await _world.TakeRequestBackAsync(Banner, theirs, isNuke);

        _banned.Should().NotContain(Target, "the ban was the request's own, not one by hand");
    }

    // Trap b: the ban of the request is older than ours.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_earlier_ban_of_a_request_counts_too(bool isNuke)
    {
        await PlaceBanRequestAsync(isNuke);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid ours = await PlaceOwnBanAsync(Place.SpamCatch);

        Result undone = await UndoAsync(Place.SpamCatch, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().Contain(Target);
        await ShouldBeRecordedAsHeldAsync(Place.SpamCatch, ours);
    }

    // Trap c: only the history tells that the ban of a nuke is gone.
    [Fact]
    public async Task A_nuke_whose_ban_ended_by_hand_does_not_hold_the_account()
    {
        await PlaceBanRequestAsync(isNuke: true);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        _banned.Remove(Target);
        _world.AddBanHistory(
            _contestedId,
            Target,
            ModerationHistoryEntryKinds.Unban,
            minutesAgo: 0
        );
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid ours = await PlaceOwnBanAsync(Place.SpamCatch);

        Result undone = await UndoAsync(Place.SpamCatch, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().NotContain(Target);
        (await RecordsAsync("ban_kept")).Should().BeEmpty();
    }

    // The same, where the nuke came after our ban and only kept a note.
    [Fact]
    public async Task A_note_of_a_nuke_from_before_an_unban_by_hand_does_not_hold_the_account()
    {
        Guid ours = await PlaceOwnBanAsync(Place.SpamCatch);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        await PlaceBanRequestAsync(isNuke: true);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        _world.AddBanHistory(
            _contestedId,
            Target,
            ModerationHistoryEntryKinds.Unban,
            minutesAgo: 0
        );

        Result undone = await UndoAsync(Place.SpamCatch, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        _banned.Should().NotContain(Target);
        (await RecordsAsync("ban_kept")).Should().BeEmpty();
    }

    // Lists and nukes are Twitch only: the same number on another platform is somebody else.
    [Fact]
    public async Task A_catch_on_another_platform_is_undone_there()
    {
        Guid ours = await PlaceOwnBanAsync(Place.SpamCatch);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        await PlaceBanRequestAsync(isNuke: false);
        Channel channel = await _world.Db.Channels.SingleAsync(row => row.Id == _contestedId);
        channel.Provider = AuthEnums.Platform.Kick;
        SpamDetection detection = await _world.Db.SpamDetections.SingleAsync();
        detection.Provider = AuthEnums.Platform.Kick;
        await _world.Db.SaveChangesAsync();

        Result undone = await UndoAsync(Place.SpamCatch, ours);

        undone.IsSuccess.Should().BeTrue(undone.ErrorMessage);
        await _otherPlatforms
            .Received(1)
            .UnbanAsync(
                _contestedId,
                AuthEnums.Platform.Kick,
                Target,
                Arg.Any<CancellationToken>()
            );
        (await RecordsAsync("ban_kept")).Should().BeEmpty();
    }

    [Theory]
    [InlineData(Place.SpamCatch, false, "mass_ban")]
    [InlineData(Place.SpamCatch, true, "network_nuke")]
    [InlineData(Place.FollowBots, false, "mass_ban")]
    [InlineData(Place.FollowBots, true, "network_nuke")]
    public async Task The_page_names_what_holds_an_undone_row_until_that_goes(
        Place place,
        bool isNuke,
        string holder
    )
    {
        Guid ours = await PlaceOwnBanAsync(place);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid theirs = await PlaceBanRequestAsync(isNuke);
        (await HeldByOnThePageAsync(place)).Should().Equal([null], "the row is not undone yet");

        await UndoAsync(place, ours);

        (await HeldByOnThePageAsync(place)).Should().Equal(holder);

        await _world.TakeRequestBackAsync(Banner, theirs, isNuke);

        (await HeldByOnThePageAsync(place)).Should().Equal([null], "nothing holds it now");
    }

    [Theory]
    [InlineData(Place.SpamCatch)]
    [InlineData(Place.FollowBots)]
    public async Task The_page_names_nothing_for_an_undone_row_that_is_free(Place place)
    {
        Guid ours = await PlaceOwnBanAsync(place);

        await UndoAsync(place, ours);

        (await HeldByOnThePageAsync(place)).Should().Equal([null]);
    }

    [Theory]
    [InlineData(false, "mass_ban")]
    [InlineData(true, "network_nuke")]
    public async Task The_answer_of_an_undo_says_that_the_account_stays_banned(
        bool isNuke,
        string holder
    )
    {
        Guid catchId = await PlaceOwnBanAsync(Place.TrustDesk);
        Guid batchId = await StoreFollowBotBlockAsync();
        Guid blockId = await StoreNetworkBlockAsync();
        _world.Clock.Advance(TimeSpan.FromHours(1));
        await PlaceBanRequestAsync(isNuke);

        Result<TrustSafetyOverturnDto> desk = await TrustDesk()
            .OverturnAsync(Reviewer, catchId, "mistake");
        Result<FollowBotRestoreDto> bots = await SpamDefense()
            .RestoreFollowBotBatchAsync(_contestedId, batchId, Banner);
        Result<NetworkBlockDto> lifted = await NetworkBlocks()
            .LiftAsync(Reviewer, blockId, "mistake");
        Result<IReadOnlyList<NetworkBlockDto>> listed = await NetworkBlocks()
            .ListAsync(Reviewer, "look");

        desk.Value.HeldBy.Should().Be(holder);
        bots.Value.Should().Be(new FollowBotRestoreDto(1, 0, 1, null));
        lifted.Value.HeldChannelCount.Should().Be(1);
        listed.Value.Should().ContainSingle().Which.HeldChannelCount.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_page_of_undone_rows_costs_the_reads_of_one_row(bool isNuke)
    {
        Guid ours = await PlaceOwnBanAsync(Place.SpamCatch);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        await PlaceBanRequestAsync(isNuke);
        await UndoAsync(Place.SpamCatch, ours);
        _world.Reads.Reads = 0;
        await HeldByOnThePageAsync(Place.SpamCatch);
        int readsOfOneRow = _world.Reads.Reads;

        await _world.PlaceRequestAsync(Banner, _contestedId, isNuke, StillFree, "1003");
        foreach (string account in new[] { StillFree, "1003", "1004" })
            await StoreUndoneCatchAsync(account);
        _world.Reads.Reads = 0;
        List<string?> page = await HeldByOnThePageAsync(Place.SpamCatch);

        page.Should().HaveCount(4).And.Contain((string?)null);
        _world.Reads.Reads.Should().Be(readsOfOneRow).And.BeGreaterThan(1);
    }

    private async Task StoreUndoneCatchAsync(string account)
    {
        _world.Db.SpamDetections.Add(
            new SpamDetection
            {
                BroadcasterId = _contestedId,
                SubjectPlatformUserId = account,
                Provider = AuthEnums.Platform.Twitch,
                Outcome = SpamOutcome.DeleteAndEscalate,
                WouldHaveBeen = SpamOutcome.DeleteAndEscalate,
                DetectedAt = Now,
                OverturnedAt = Now,
            }
        );
        await SaveAsync();
    }

    private async Task<List<string?>> HeldByOnThePageAsync(Place place) =>
        place switch
        {
            Place.FollowBots =>
            [
                .. (await SpamDefense().GetFollowBotBlocksAsync(_contestedId)).Select(row =>
                    row.HeldBy
                ),
            ],
            _ =>
            [
                .. (await SpamDefense().GetDetectionsAsync(_contestedId)).Select(row => row.HeldBy),
            ],
        };

    private DateTime Now => _world.Clock.GetUtcNow().UtcDateTime;

    private void CountUnbansOfAnUnrestrictedAccount()
    {
        _world
            .Moderation.When(twitch =>
                twitch.UnbanUserAsync(_contestedId, Target, Arg.Any<CancellationToken>())
            )
            .Do(_ => CountWhenFree());
        _world
            .Moderation.When(twitch =>
                twitch.UnbanAsOperatorAsync(
                    Arg.Any<Guid>(),
                    Contested,
                    Target,
                    Arg.Any<CancellationToken>()
                )
            )
            .Do(_ => CountWhenFree());
    }

    private void CountWhenFree()
    {
        if (!_restricted.Contains((Contested, Target)))
            _freed++;
    }

    // A list skips a channel where all its accounts are banned already, so it names one that is still free.
    private Task<Guid> PlaceBanRequestAsync(bool isNuke) =>
        _world.PlaceRequestAsync(Banner, _contestedId, isNuke, Target, StillFree);

    /// <summary>The bot bans the account by itself, and Twitch reports it. Returns what to undo.</summary>
    private async Task<Guid> PlaceOwnBanAsync(Place place)
    {
        await _world.Moderation.BanUserAsync(_contestedId, Target, "spam", CancellationToken.None);
        _world.AddBanHistory(_contestedId, Target, ModerationHistoryEntryKinds.Ban, minutesAgo: 0);
        return place switch
        {
            Place.NetworkBlock => await StoreNetworkBlockAsync(),
            Place.FollowBots => await StoreFollowBotBlockAsync(),
            _ => await StoreDetectionAsync(),
        };
    }

    // Twitch does not count a timeout as a ban.
    private Task<Guid> PlaceOwnTimeoutAsync() => StoreDetectionAsync();

    private async Task<Guid> StoreDetectionAsync()
    {
        SpamDetection detection = new()
        {
            BroadcasterId = _contestedId,
            SubjectPlatformUserId = Target,
            Provider = AuthEnums.Platform.Twitch,
            Outcome = SpamOutcome.DeleteAndEscalate,
            WouldHaveBeen = SpamOutcome.DeleteAndEscalate,
            DetectedAt = Now,
        };
        _world.Db.SpamDetections.Add(detection);
        await SaveAsync();
        return detection.Id;
    }

    private async Task<Guid> StoreFollowBotBlockAsync()
    {
        FollowBotBlock block = new()
        {
            BroadcasterId = _contestedId,
            BatchId = Guid.NewGuid(),
            SubjectPlatformUserId = Target,
            BlockedAt = Now,
        };
        _world.Db.FollowBotBlocks.Add(block);
        await SaveAsync();
        return block.BatchId;
    }

    private async Task<Guid> StoreNetworkBlockAsync()
    {
        NetworkBlock block = new()
        {
            TargetUserId = Guid.NewGuid(),
            TargetTwitchUserId = Target,
            Justification = "raids",
            AppliedByPrincipalId = Reviewer,
            AppliedAt = Now,
        };
        _world.Db.NetworkBlocks.Add(block);
        _world.Db.Records.Add(NetworkBlockLeg.Create(_contestedId, Reviewer, block));
        await SaveAsync();
        return block.Id;
    }

    private async Task SaveAsync()
    {
        await _world.Db.SaveChangesAsync();
        _world.Db.ChangeTracker.Clear();
    }

    /// <summary>The undo through the service that really does it.</summary>
    private async Task<Result> UndoAsync(Place place, Guid id)
    {
        Result undone = place switch
        {
            Place.NetworkBlock => await NetworkBlocks().LiftAsync(Reviewer, id, "mistake"),
            Place.Campaign => await RestoreCampaignAsync(),
            Place.SpamCatch => await SpamDefense().OverturnDetectionAsync(_contestedId, id, Banner),
            Place.FollowBots => await SpamDefense()
                .RestoreFollowBotBatchAsync(_contestedId, id, Banner),
            _ => await TrustDesk().OverturnAsync(Reviewer, id, "mistake"),
        };
        _world.Db.ChangeTracker.Clear();
        return undone;
    }

    private async Task<Result> RestoreCampaignAsync()
    {
        _campaign = await Campaigns().RestoreAsync(_contestedId, [Target], Now);
        // SpamCorrelationService, the caller, saves the shared context.
        await _world.Db.SaveChangesAsync();
        return _campaign.IsComplete switch
        {
            true => Result.Success(),
            false => Result.Failure(_campaign.RefusalReason ?? "no reason"),
        };
    }

    /// <summary>The undo is done, but the record does not say that the account went free.</summary>
    private async Task ShouldBeRecordedAsHeldAsync(Place place, Guid id)
    {
        (await RecordsAsync("\"Action\":\"unban\"")).Should().BeEmpty();
        switch (place)
        {
            case Place.NetworkBlock:
                NetworkBlock block = await _world.Db.NetworkBlocks.SingleAsync(row => row.Id == id);
                block.Status.Should().Be(NetworkBlockStatus.Lifted);
                block.RestoredChannelCount.Should().Be(0);
                block.LiftFailedChannelIds.Should().BeEmpty();
                (await RecordsAsync("\"HeldByOther\":\"")).Should().ContainSingle();
                return;
            case Place.Campaign:
                _campaign.Held.Should().Equal(Target);
                _campaign.Restored.Should().BeEmpty();
                _campaign.Failed.Should().BeEmpty();
                return;
            case Place.FollowBots:
                (await _world.Db.FollowBotBlocks.SingleAsync()).RestoredAt.Should().Be(Now);
                await _twitchUsers
                    .Received(1)
                    .UnblockUserAsync(_contestedId, Target, Arg.Any<CancellationToken>());
                break;
            default:
                (await _world.Db.SpamDetections.SingleAsync()).OverturnedAt.Should().Be(Now);
                break;
        }
        string kept = (await RecordsAsync("\"Action\":\"ban_kept\""))
            .Should()
            .ContainSingle()
            .Which;
        kept.Should().Contain(Target).And.Contain("still holds it");
    }

    private async Task<List<string>> RecordsAsync(string text) =>
        await _world
            .Db.Records.Where(record =>
                record.BroadcasterId == _contestedId && record.Data.Contains(text)
            )
            .Select(record => record.Data)
            .ToListAsync();

    private NetworkBlockService NetworkBlocks() =>
        new(
            _world.Db,
            AllowingGate(),
            _world.Moderation,
            Substitute.For<ISessionService>(),
            _world.OwnBans(),
            _world.Clock,
            NullLogger<NetworkBlockService>.Instance
        );

    private SpamCampaignReversalExecutor Campaigns() =>
        new(
            _world.Db,
            Moderation(),
            _signer,
            _world.OwnBans(),
            NullLogger<SpamCampaignReversalExecutor>.Instance
        );

    private TrustSafetyReviewService TrustDesk() =>
        new(_world.Db, AllowingGate(), Moderation(), _signer, _world.OwnBans(), _world.Clock);

    private SpamDefenseService SpamDefense() =>
        new(
            _world.Db,
            _world.Clock,
            Moderation(),
            new CurrentTenantService(),
            _twitchUsers,
            Substitute.For<IFollowStateService>(),
            new StaffMessageEchoes(_world.Db, _world.Clock),
            new OperatorModeratedSenders(
                _world.Db,
                SpamDefenseServiceTests.NoModeratedChannels(),
                new MemoryCache(new MemoryCacheOptions())
            ),
            _signer,
            _world.OwnBans()
        );

    private ModerationService Moderation() =>
        new(
            _world.Db,
            _world.Moderation,
            _world.Moderators,
            Substitute.For<IChannelRegistry>(),
            _world.Clock,
            NullLogger<ModerationService>.Instance,
            new RecordingEventBus(),
            _otherPlatforms,
            _world.Flags()
        );

    private static IPlatformIamService AllowingGate()
    {
        IPlatformIamService iam = Substitute.For<IPlatformIamService>();
        iam.AuthorizePlatformAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(Result.Success(true));
        return iam;
    }
}
