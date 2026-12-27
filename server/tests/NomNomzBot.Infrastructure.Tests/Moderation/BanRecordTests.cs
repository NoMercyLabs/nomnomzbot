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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Trust.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Trust;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>Every ban and unban keeps one record of who is banned.</summary>
public sealed class BanRecordTests : IDisposable
{
    private const string Viewer = "4242";
    private const string OtherViewer = "5005";
    private const string Kick = AuthEnums.Platform.Kick;
    private const string Twitch = AuthEnums.Platform.Twitch;

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000ba01");
    private static readonly Guid Operator = Guid.Parse("0192a000-0000-7000-8000-00000000ba02");
    private static readonly DateTime Noon = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly ModerationServiceTestDbContext _db = ModerationServiceTestDbContext.New();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IChannelPlatformModerator _platforms =
        Substitute.For<IChannelPlatformModerator>();

    public void Dispose() => _db.Dispose();

    private void AddChannel(string provider)
    {
        _db.Channels.Add(
            new()
            {
                Id = Channel,
                Provider = provider,
                TwitchChannelId = "1001",
                ExternalChannelId = "1001",
                OwnerUserId = Guid.NewGuid(),
                Name = "c",
                NameNormalized = "c",
            }
        );
        _db.SaveChanges();
    }

    private ModerationService Service() =>
        new(
            _db,
            _twitch,
            Substitute.For<ITwitchModeratorsApi>(),
            Substitute.For<IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            Substitute.For<IEventBus>(),
            _platforms,
            Substitute.For<ILowTrustStatusService>()
        );

    private static UserBannedEvent Banned(DateTime at) =>
        new()
        {
            BroadcasterId = Channel,
            OccurredAt = new(at),
            TargetUserId = Viewer,
            TargetDisplayName = "Viewer",
            ModeratorUserId = "9000",
            ModeratorDisplayName = "ModAlice",
            Reason = "spam",
        };

    private static UserUnbannedEvent Unbanned(DateTime at) =>
        new()
        {
            BroadcasterId = Channel,
            OccurredAt = new(at),
            TargetUserId = Viewer,
            ModeratorUserId = "9000",
        };

    private Task<List<string>> MarkedKeysAsync() =>
        _db.Configurations.AsNoTracking().Select(row => row.Key).ToListAsync();

    [Fact]
    public async Task A_ban_and_then_an_unban_leave_no_mark_and_one_lifted_ban_in_the_history()
    {
        Guid person = Guid.CreateVersion7();
        _db.Users.Add(
            new()
            {
                Id = person,
                TwitchUserId = Viewer,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
            }
        );
        _db.UserIdentities.Add(
            new()
            {
                UserId = person,
                Provider = Twitch,
                ProviderUserId = Viewer,
                ProviderUsername = "viewer",
            }
        );
        await _db.SaveChangesAsync();
        ITrustPolicyService trustPolicy = Substitute.For<ITrustPolicyService>();
        trustPolicy
            .GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(TrustScoreCalculator.DefaultPolicy);
        RecordingEventBus bus = new();
        ModerationProjectionService projections = new(
            _db,
            Substitute.For<IModerationService>(),
            trustPolicy,
            bus,
            new FakeTimeProvider(new(Noon)),
            NullLogger<ModerationProjectionService>.Instance,
            new UserIdentityService(
                _db,
                Substitute.For<IServiceScopeFactory>(),
                TimeProvider.System,
                bus
            )
        );

        await new UserBannedRecordHandler(_db).HandleAsync(Banned(Noon));
        IBotModerationMarks marks = Substitute.For<IBotModerationMarks>();
        await new UserBannedProjectionHandler(projections, marks).HandleAsync(Banned(Noon));
        await new UserUnbannedRecordHandler(_db).HandleAsync(Unbanned(Noon.AddHours(1)));
        await new UserUnbannedProjectionHandler(projections, marks).HandleAsync(
            Unbanned(Noon.AddHours(1))
        );

        (await MarkedKeysAsync()).Should().BeEmpty();
        StreamBanFilter filter = new(_db);
        (await filter.ForChannelAsync(Channel, default))
            .HasAccount(Twitch, Viewer)
            .Should()
            .BeFalse();
        PastBan past = (await filter.HistoryAsync(Channel, Twitch, Viewer, default))
            .Should()
            .ContainSingle()
            .Subject;
        past.BannedAt.Should().Be(Noon);
        past.UnbannedAt.Should().Be(Noon.AddHours(1));
    }

    [Fact]
    public async Task An_unban_removes_the_mark_of_that_person_only()
    {
        AddChannel(Twitch);
        foreach (string viewer in new[] { Viewer, OtherViewer })
            await BanRecords.MarkAsync(
                _db,
                Channel,
                Twitch,
                new(viewer, null, null, null, "spam", null, Noon),
                default
            );
        _twitch
            .UnbanAsOperatorAsync(default, default!, default!)
            .ReturnsForAnyArgs(Result.Success());

        await Service().UnbanAsync(Channel.ToString(), Operator, Viewer);

        (await MarkedKeysAsync()).Should().Equal("ban:5005");
    }

    [Fact]
    public async Task An_unban_told_late_does_not_remove_a_newer_ban()
    {
        await new UserBannedRecordHandler(_db).HandleAsync(Banned(Noon));

        await new UserUnbannedRecordHandler(_db).HandleAsync(Unbanned(Noon.AddHours(-1)));

        (await MarkedKeysAsync()).Should().Equal("ban:4242");
    }

    [Fact]
    public async Task A_kick_unban_is_stored_as_a_kick_unban()
    {
        AddChannel(Kick);
        _platforms
            .UnbanAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(Result.Success());

        await Service().UnbanAsync(Channel.ToString(), Operator, Viewer);

        (await _db.Records.AsNoTracking().SingleAsync())
            .Data.Should()
            .Contain("\"Provider\":\"kick\"");
    }

    [Fact]
    public async Task An_old_kick_unban_stored_as_twitch_still_lifts_the_kick_ban()
    {
        AddChannel(Kick);
        _db.ModerationHistoryEntries.Add(
            new()
            {
                BroadcasterId = Channel,
                SubjectUserId = Guid.NewGuid(),
                SubjectTwitchUserId = Viewer,
                Provider = Kick,
                ActionType = ModerationHistoryEntryKinds.Ban,
                OccurredAt = Noon,
            }
        );
        _db.Records.Add(
            new()
            {
                BroadcasterId = Channel,
                RecordType = "moderation_action",
                Data = """{"Action":"unban","TargetUserId":"4242","Provider":"twitch"}""",
                UserId = Operator.ToString(),
                CreatedAt = Noon.AddHours(1),
            }
        );
        await _db.SaveChangesAsync();

        BannedPeople banned = await new StreamBanFilter(_db).ForChannelAsync(Channel, default);

        banned.HasAccount(Kick, Viewer).Should().BeFalse();
    }
}
