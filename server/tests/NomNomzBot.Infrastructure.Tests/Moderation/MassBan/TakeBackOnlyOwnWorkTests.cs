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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.Entities;
using NSubstitute;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// WP-DOC-231: taking a nuke or a shared ban list back only undoes what it did itself. What a channel did by hand
/// stays, and an account that another nuke or list still holds is freed when the last one goes.
/// </summary>
public sealed class TakeBackOnlyOwnWorkTests : IDisposable
{
    private const string Served = "5001";
    private const string NeverSignedUp = "7001";
    private const string Target = "1001";

    private readonly MassBanTestWorld _world = new();
    private readonly Guid _ownId;
    private readonly Guid _servedId;
    private readonly HashSet<string> _banned;
    private readonly HashSet<(string ChannelTwitchId, string Account)> _restricted;
    private int _nextNewcomer = 2001;

    public TakeBackOnlyOwnWorkTests()
    {
        _ownId = _world.OwnChannel("9001", "stoney");
        _servedId = _world.ServedChannel(Served, "opted_in");
        _world.UnservedChannel(NeverSignedUp, "unserved");
        _world.ModeratorOptIn(NeverSignedUp, "unserved");
        _banned = _world.RememberBans();
        _restricted = _world.RememberRestrictions();
    }

    public void Dispose() => _world.Db.Dispose();

    [Fact]
    public async Task A_nuke_taken_back_leaves_the_ban_and_the_restriction_that_were_there_before()
    {
        _banned.Add(Target);
        _restricted.Add((Served, Target));
        await _world.ReportRestrictionAsync(_servedId, Target);

        Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsync(_world.Nuke(), Target);
        await TakeNukeBackAsync(nuked.Value.Id);

        nuked.Value.Status.Should().Be(NetworkNukeStatus.Active);
        nuked.Value.ChannelCount.Should().Be(3);
        _banned.Should().Equal(Target);
        _restricted.Should().Equal((Served, Target));
    }

    [Fact]
    public async Task A_ban_by_hand_after_a_nuke_stays_when_the_nuke_is_taken_back()
    {
        Guid nuke = await PlaceAsync(isNuke: true);
        _world.Clock.Advance(TimeSpan.FromDays(10));
        // The channel freed the account and banned it again.
        _world.AddBanHistory(_ownId, Target, ModerationHistoryEntryKinds.Ban, minutesAgo: 0);

        await TakeNukeBackAsync(nuke);

        _banned.Should().Equal(Target);
        _restricted.Should().BeEmpty();
    }

    // The nuke of the first two rows skips the served channel, because the list already holds the account there.
    [Theory]
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, true)]
    public async Task An_account_goes_free_with_the_last_nuke_or_list_that_holds_it(
        bool olderIsNuke,
        bool youngerIsNuke,
        bool olderGoesFirst,
        bool servedChannelStaysRestricted
    )
    {
        Guid older = await PlaceAsync(olderIsNuke);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        Guid younger = await PlaceAsync(youngerIsNuke);
        (Guid Id, bool IsNuke)[] order = olderGoesFirst switch
        {
            true => [(older, olderIsNuke), (younger, youngerIsNuke)],
            false => [(younger, youngerIsNuke), (older, olderIsNuke)],
        };

        await TakeBackAsync(order[0].Id, order[0].IsNuke);

        _banned.Should().Contain(Target);
        _restricted.Should().Contain((NeverSignedUp, Target));
        _restricted.Contains((Served, Target)).Should().Be(servedChannelStaysRestricted);

        await TakeBackAsync(order[1].Id, order[1].IsNuke);

        _banned.Should().NotContain(Target);
        _restricted.Select(held => held.Account).Should().NotContain(Target);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_younger_nuke_frees_the_account_when_the_older_request_was_deleted(
        bool olderIsNuke
    )
    {
        await PlaceAsync(olderIsNuke);
        _world.Clock.Advance(TimeSpan.FromDays(50));
        Guid younger = await PlaceAsync(isNuke: true);

        await _world.TrimAfterAsync(days: 41);
        await TakeNukeBackAsync(younger);

        // The ban of a deleted nuke stays for good; it is in the log of the channel itself.
        _banned.Contains(Target).Should().Be(olderIsNuke);
        _restricted.Contains((NeverSignedUp, Target)).Should().BeFalse();
        // Only a second nuke reached the served channel: a list that holds the account there keeps a nuke out.
        _restricted.Contains((Served, Target)).Should().Be(!olderIsNuke);
    }

    [Fact]
    public async Task The_lift_of_a_take_back_is_not_remembered_as_one_by_hand()
    {
        _world
            .Moderation.RemoveSuspiciousStatusAsOperatorAsync(
                MassBanTestWorld.Operator,
                Served,
                Target,
                Arg.Any<CancellationToken>()
            )
            .Returns(async _ =>
            {
                // Twitch reports the lift before the take-back is done.
                await _world.ReportLiftAsync(_servedId, Target);
                return Result.Success<TwitchSuspiciousUserStatus>(null!);
            });
        Guid nuke = await PlaceAsync(isNuke: true);
        await TakeNukeBackAsync(nuke);
        _world.Moderation.ClearReceivedCalls();

        await PlaceAsync(isNuke: false);

        await _world.RestrictCallsAsync(Served, Target, times: 1);
    }

    [Fact]
    public async Task A_nuke_from_before_the_note_is_taken_back_as_before_and_the_log_says_so_without_names()
    {
        _restricted.Add((Served, Target));
        await _world.ReportRestrictionAsync(_servedId, Target);
        Guid nuke = await PlaceAsync(isNuke: true);
        await StoreAsOldRecordsAsync(nuke);

        await TakeNukeBackAsync(nuke);

        _banned.Should().BeEmpty();
        _restricted.Should().BeEmpty();
        List<string> notes =
        [
            .. _world
                .NukeLog.Entries.Where(entry => entry.Level == LogLevel.Information)
                .Select(entry => entry.Message),
        ];
        notes.Should().HaveCount(2, "one for each restricted channel");
        notes
            .Should()
            .OnlyContain(note =>
                note.Contains(nuke.ToString()) && !note.Contains(Target) && !note.Contains(Served)
            );
    }

    private async Task<Guid> PlaceAsync(bool isNuke)
    {
        if (isNuke)
        {
            Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsync(_world.Nuke(), Target);
            await ReportStandingAsync();
            return nuked.Value.Id;
        }

        // A list that holds nobody new is not made, so each one names another account too.
        await _world.RunListAsync(Target, $"{_nextNewcomer++}");
        await ReportStandingAsync();
        return await _world
            .Db.MassBanBatches.OrderByDescending(batch => batch.RequestedAt)
            .Select(batch => batch.Id)
            .FirstAsync();
    }

    // The bot hears of a restriction only in a channel it serves.
    private async Task ReportStandingAsync()
    {
        if (_restricted.Contains((Served, Target)))
            await _world.ReportRestrictionAsync(_servedId, Target);
    }

    private Task TakeBackAsync(Guid requestId, bool isNuke) =>
        isNuke switch
        {
            true => TakeNukeBackAsync(requestId),
            false => _world.TakeListBackAsync(requestId),
        };

    private async Task TakeNukeBackAsync(Guid nukeId)
    {
        Result<NetworkNukeBatchDto> reverted = await _world
            .Nuke()
            .RevertAsync(MassBanTestWorld.Operator, nukeId);
        reverted.IsSuccess.Should().BeTrue(reverted.ErrorMessage);
        _world.Db.ChangeTracker.Clear();
    }

    // The stored text of a record as the bot wrote it before 2026-12-28.
    private async Task StoreAsOldRecordsAsync(Guid nukeId)
    {
        List<RecordEntity> records = await _world
            .Db.Records.IgnoreQueryFilters()
            .Where(record => record.Data.Contains(nukeId.ToString()))
            .ToListAsync();
        foreach (RecordEntity record in records)
        {
            string? restrictedIn = new[] { Served, NeverSignedUp }.FirstOrDefault(channel =>
                record.Data.Contains($"\"{channel}\"")
            );
            record.Data = restrictedIn switch
            {
                null => $$"""
                    {"Action":"nuke","TargetUserId":"{{Target}}","Provider":"twitch","Reason":"bot raid","Origin":"network_nuke","OriginChannelId":"{{_ownId}}","NetworkNukeBatchId":"{{nukeId}}","ChannelTwitchId":null,"TakeBackFailed":false}
                    """,
                _ => $$"""
                    {"Action":"restrict","TargetUserId":"{{Target}}","Provider":"twitch","Reason":null,"Origin":"network_nuke","OriginChannelId":"{{_ownId}}","NetworkNukeBatchId":"{{nukeId}}","ChannelTwitchId":"{{restrictedIn}}","TakeBackFailed":false}
                    """,
            };
        }
        await _world.Db.SaveChangesAsync();
        _world.Db.ChangeTracker.Clear();
    }
}
