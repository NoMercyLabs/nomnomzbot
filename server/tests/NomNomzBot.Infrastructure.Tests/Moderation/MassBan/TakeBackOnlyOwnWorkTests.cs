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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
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

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public async Task An_account_goes_free_with_the_last_nuke_or_list_that_holds_it(
        bool olderIsNuke,
        bool youngerIsNuke,
        bool olderGoesFirst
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
        _restricted.Should().Contain((Served, Target));

        await TakeBackAsync(order[1].Id, order[1].IsNuke);

        _banned.Should().NotContain(Target);
        _restricted.Select(held => held.Account).Should().NotContain(Target);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task The_younger_request_frees_the_account_when_the_older_one_was_deleted(
        bool olderIsNuke,
        bool youngerIsNuke
    )
    {
        await PlaceAsync(olderIsNuke);
        _world.Clock.Advance(TimeSpan.FromDays(50));
        Guid younger = await PlaceAsync(youngerIsNuke);

        await _world.TrimAfterAsync(days: 41);
        _banned.Should().Equal(Target);
        _restricted.Should().BeEquivalentTo([(Served, Target), (NeverSignedUp, Target)]);
        await TakeBackAsync(younger, youngerIsNuke);

        _banned.Should().BeEmpty();
        _restricted.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_younger_request_counts_a_held_account_without_asking_Twitch_again(
        bool youngerIsNuke
    )
    {
        await PlaceAsync(isNuke: false);
        _world.Clock.Advance(TimeSpan.FromHours(1));

        Guid younger = await PlaceAsync(youngerIsNuke);

        await _world.RestrictCallsAsync(Served, Target, times: 1);
        (await NotedInServedAsync(younger, youngerIsNuke)).Should().BeTrue();
        if (youngerIsNuke)
        {
            NetworkNukeBatch nuke = await _world.Db.NetworkNukeBatches.SingleAsync();
            nuke.ChannelCount.Should().Be(3);
            nuke.Status.Should().Be(NetworkNukeStatus.Active);
            return;
        }
        MassBanBatchReport report = (
            await _world.Consent().ListBatchesAsync(MassBanTestWorld.Operator)
        ).First(batch => batch.ChannelLogin == "opted_in");
        report.RequestedAt.Should().Be(_world.Clock.GetUtcNow().UtcDateTime);
        report.Total.Should().Be(1);
        report.Banned.Should().Be(1);
        report.CompletedAt.Should().NotBeNull();
        (await _world.SendNoticesAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_ban_and_a_restriction_by_hand_are_never_taken_over(bool youngerIsNuke)
    {
        _banned.Add(Target);
        _world.AddBanHistory(_ownId, Target, ModerationHistoryEntryKinds.Ban, minutesAgo: 30);
        _restricted.Add((Served, Target));
        await _world.ReportRestrictionAsync(_servedId, Target);
        Guid older = await PlaceAsync(isNuke: false);
        _world.Clock.Advance(TimeSpan.FromHours(1));

        Guid younger = await PlaceAsync(youngerIsNuke);
        (await NotedInServedAsync(younger, youngerIsNuke)).Should().BeFalse();
        await TakeBackAsync(older, isNuke: false);
        await TakeBackAsync(younger, youngerIsNuke);

        _banned.Should().Equal(Target);
        _restricted.Should().Equal((Served, Target));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_channel_that_is_closed_to_the_younger_request_gets_no_note(
        bool youngerIsNuke,
        bool grantIsMissing
    )
    {
        Guid older = await PlaceAsync(isNuke: false);
        _world.Clock.Advance(TimeSpan.FromHours(1));
        if (grantIsMissing)
            _world.WithoutRestrictGrant();
        else
            await SwitchOptInOffAsync();

        Guid younger = await PlaceAsync(youngerIsNuke);
        (await NotedInServedAsync(younger, youngerIsNuke)).Should().BeFalse();
        await TakeBackAsync(older, isNuke: false);

        _restricted.Should().NotContain((Served, Target));
    }

    private async Task SwitchOptInOffAsync()
    {
        Channel served = await _world.Db.Channels.SingleAsync(channel => channel.Id == _servedId);
        served.AcceptsModeratorMassBans = false;
        await _world.Db.SaveChangesAsync();
        _world.Db.ChangeTracker.Clear();
    }

    // Whether the request keeps anything about the account in the served channel.
    private async Task<bool> NotedInServedAsync(Guid requestId, bool isNuke)
    {
        if (isNuke)
            return await _world
                .Db.Records.IgnoreQueryFilters()
                .AnyAsync(record =>
                    record.Data.Contains(requestId.ToString())
                    && record.Data.Contains($"\"ChannelTwitchId\":\"{Served}\"")
                );
        MassBanBatch request = await _world.Db.MassBanBatches.SingleAsync(batch =>
            batch.Id == requestId
        );
        return await _world.Db.MassBanBatches.AnyAsync(batch =>
            batch.RequestedAt == request.RequestedAt && batch.ChannelTwitchId == Served
        );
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
        bool wasBanned = _banned.Contains(Target);
        if (isNuke)
        {
            Result<NetworkNukeBatchDto> nuked = await _world.RunNukeAsync(_world.Nuke(), Target);
            await ReportStandingAsync(wasBanned);
            return nuked.Value.Id;
        }

        await _world.RunListAsync(Target);
        await ReportStandingAsync(wasBanned);
        return await _world
            .Db.MassBanBatches.OrderByDescending(batch => batch.RequestedAt)
            .Select(batch => batch.Id)
            .FirstAsync();
    }

    // The bot hears of a new ban, and of a restriction only in a channel it serves.
    private async Task ReportStandingAsync(bool wasBanned)
    {
        if (!wasBanned && _banned.Contains(Target))
            _world.AddBanHistory(_ownId, Target, ModerationHistoryEntryKinds.Ban, minutesAgo: 0);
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
