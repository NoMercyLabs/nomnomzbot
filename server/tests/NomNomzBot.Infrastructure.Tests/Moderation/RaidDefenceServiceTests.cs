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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.RaidDefence;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.DevPlatform;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Moderation.RaidDefence;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The raid defence follows a raid wave end to end on made-up accounts: who is silenced, what Twitch is
/// asked to do, what the streamer sees, and that a person can always undo it. It never bans.
/// </summary>
public sealed class RaidDefenceServiceTests : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("0199e000-0000-7000-8000-0000000003b1");
    private const string HateLine = "this channel is a joke and so are you all";

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _clock = new(new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly CapturingEventBus _bus = new();
    private RaidObservationWindow _windows = new();

    public RaidDefenceServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using AppDbContext db = NewDb();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        // The channel let the bot act. A channel that never chose is watch-only.
        db.SpamDefensePolicies.Add(new() { BroadcasterId = Tenant, DryRun = false });
        db.SaveChanges();

        _twitch
            .AddSuspiciousStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchSuspiciousUserStatus(
                        call.ArgAt<string>(1),
                        "b",
                        "m",
                        DateTimeOffset.UtcNow,
                        "RESTRICTED",
                        []
                    )
                )
            );
        _twitch
            .RemoveSuspiciousStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(
                    new TwitchSuspiciousUserStatus(
                        call.ArgAt<string>(1),
                        "b",
                        "m",
                        DateTimeOffset.UtcNow,
                        "NO_TREATMENT",
                        []
                    )
                )
            );
        _twitch
            .GetShieldModeStatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TwitchShieldModeStatus(false, "m", "m", "M", null)));
        _twitch
            .UpdateShieldModeStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(new TwitchShieldModeStatus(call.ArgAt<bool>(1), "m", "m", "M", null))
            );
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Friendly_big_raid_restricts_nobody_and_the_wave_closes()
    {
        await OpenRaidAsync();
        for (int i = 0; i < 40; i++)
            await ChatAsync($"viewer{i}", VariedLine(i));

        await Restricts(0);
        _bus.EventsOf<RaidWaveSuspectedEvent>().Should().BeEmpty();

        _clock.Advance(TimeSpan.FromMinutes(11));
        (await NewService().CloseQuietWavesAsync()).Should().Be(1);

        using AppDbContext db = NewDb();
        RaidWave wave = await db.RaidWaves.Include(w => w.Members).SingleAsync();
        wave.State.Should().Be(RaidWaveStates.Closed);
        wave.Members.Should().BeEmpty();
    }

    [Fact]
    public async Task Hate_raid_restricts_every_stranger_hides_them_and_never_bans()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        await Restricts(20);
        await _twitch.DidNotReceiveWithAnyArgs().BanUserAsync(default, default!, default);
        await using AppDbContext db = NewDb();
        RaidWave wave = await db.RaidWaves.Include(w => w.Members).SingleAsync();
        wave.State.Should().Be(RaidWaveStates.Suspected);
        wave.Trigger.Should().Be(RaidWaveTriggers.Raid);
        wave.Members.Should().HaveCount(20);
        wave.Members.Should().OnlyContain(m => m.RestrictApplied && m.ReleasedAt == null);
        wave.Members.Should().OnlyContain(m => m.Mark == RaidWaveMarks.GeneratedNames);
        wave.ShieldStartedByBot.Should().BeTrue();
        await _twitch
            .Received(1)
            .UpdateShieldModeStatusAsync(Tenant, true, Arg.Any<CancellationToken>());
        _bus.EventsOf<RaidWaveSuspectedEvent>().Should().ContainSingle();

        RaidSilenceGate gate = new(db);
        (await gate.IsSilencedAsync(Tenant, StrangerId(0))).Should().BeTrue();
        (await gate.IsSilencedAsync(Tenant, "someone-else")).Should().BeFalse();
    }

    [Fact]
    public async Task A_known_member_in_the_crowd_is_never_restricted()
    {
        await SeedEarlierChatAsync("known-1");
        await SeedEarlierChatAsync("known-2");
        await OpenRaidAsync();
        await ChatAsync("knownone", HateLine, "known-1");
        await ChatAsync("knowntwo", HateLine, "known-2");
        await PostHateRaidAsync(20);

        await Restricts(20);
        await _twitch
            .DidNotReceive()
            .AddSuspiciousStatusAsync(
                Tenant,
                Arg.Is<string>(id => id.StartsWith("known")),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Hate_burst_without_a_raid_opens_a_burst_wave_and_silences_the_strangers()
    {
        for (int i = 0; i < 15; i++)
        {
            await ChatAsync(StrangerLogin(i), HateLine, StrangerId(i));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        await using AppDbContext db = NewDb();
        RaidWave wave = await db.RaidWaves.Include(w => w.Members).SingleAsync();
        wave.Trigger.Should().Be(RaidWaveTriggers.Burst);
        wave.State.Should().Be(RaidWaveStates.Suspected);
        wave.Members.Should().HaveCount(15);
        await Restricts(15);
    }

    [Fact]
    public async Task Release_all_lifts_every_restriction_and_turns_the_bots_own_shield_off()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);
        Guid waveId = await WaveIdAsync();

        Result<int> released = await NewService().ReleaseAllAsync(Tenant, waveId, "mod-1");

        released.IsSuccess.Should().BeTrue();
        released.Value.Should().Be(20);
        await _twitch
            .Received(20)
            .RemoveSuspiciousStatusAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _twitch
            .Received(1)
            .UpdateShieldModeStatusAsync(Tenant, false, Arg.Any<CancellationToken>());
        await using AppDbContext db = NewDb();
        RaidWave wave = await db.RaidWaves.Include(w => w.Members).SingleAsync();
        wave.State.Should().Be(RaidWaveStates.Released);
        wave.DecidedBy.Should().Be("mod-1");
        wave.ShieldStartedByBot.Should().BeFalse();
        wave.Members.Should().OnlyContain(m => m.ReleasedAt != null && m.ReleasedBy == "mod-1");
        (await new RaidSilenceGate(db).IsSilencedAsync(Tenant, StrangerId(0))).Should().BeFalse();
    }

    [Fact]
    public async Task A_viewbot_raid_with_no_chat_triggers_no_action()
    {
        await OpenRaidAsync(viewers: 9001);
        _clock.Advance(TimeSpan.FromMinutes(5));

        await Restricts(0);
        await _twitch.DidNotReceiveWithAnyArgs().UpdateShieldModeStatusAsync(default, default);
        await using AppDbContext db = NewDb();
        (await db.RaidWaveMembers.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task One_troll_in_a_friendly_raid_raises_no_wave_suspicion()
    {
        await OpenRaidAsync();
        for (int i = 0; i < 30; i++)
            await ChatAsync($"viewer{i}", VariedLine(i));
        await ChatAsync("troll", HateLine);

        await Restricts(0);
        _bus.EventsOf<RaidWaveSuspectedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_refused_restrict_still_silences_the_output_and_alerts_once_with_the_scope()
    {
        _twitch
            .AddSuspiciousStatusAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchSuspiciousUserStatus>("403", TwitchErrorCodes.Forbidden));
        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        await using AppDbContext db = NewDb();
        (await new RaidSilenceGate(db).IsSilencedAsync(Tenant, StrangerId(3))).Should().BeTrue();
        (await db.RaidWaveMembers.CountAsync(m => m.RestrictApplied)).Should().Be(0);
        List<RaidDefenceActionFailedEvent> alerts = _bus.EventsOf<RaidDefenceActionFailedEvent>()
            .Where(e => e.Action == "restrict")
            .ToList();
        alerts.Should().ContainSingle();
        alerts[0].MissingScope.Should().Be(TwitchScopes.ModeratorManageSuspiciousUsers);
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_a_wave_still_releases_every_member()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);
        Guid waveId = await WaveIdAsync();

        _windows = new();
        Result<int> released = await NewService().ReleaseAllAsync(Tenant, waveId, "mod-1");

        released.Value.Should().Be(20);
        await using AppDbContext db = NewDb();
        (await db.RaidWaveMembers.CountAsync(m => m.ReleasedAt == null)).Should().Be(0);
    }

    [Fact]
    public void The_judge_marks_nothing_for_short_lines_even_from_many_strangers()
    {
        List<RaidObservation> crowd = Enumerable
            .Range(0, 30)
            .Select(i => new RaidObservation($"u{i}", $"viewer{i}", "hi hi hi", false))
            .ToList();

        RaidWaveJudge.Judge(crowd, false).Should().BeEmpty();
    }

    [Fact]
    public void The_judge_names_generated_logins_and_leaves_known_members_out()
    {
        List<RaidObservation> crowd =
        [
            .. Enumerable
                .Range(0, 4)
                .Select(i => new RaidObservation($"s{i}", StrangerLogin(i), HateLine, false)),
            new("k1", "knownfriend", HateLine, true),
        ];

        IReadOnlyList<RaidMarkedStranger> marked = RaidWaveJudge.Judge(crowd, false);

        marked.Select(m => m.UserId).Should().BeEquivalentTo("s0", "s1", "s2", "s3");
        marked.Should().OnlyContain(m => m.Mark == RaidWaveMarks.GeneratedNames);
    }

    [Theory]
    [InlineData("chosen")]
    [InlineData("never configured")]
    [InlineData("observation week")]
    public async Task Watch_only_records_the_wave_warns_and_changes_nothing_in_the_channel(
        string why
    )
    {
        await SetPolicyAsync(
            why switch
            {
                "chosen" => new() { BroadcasterId = Tenant, DryRun = true },
                "observation week" => new()
                {
                    BroadcasterId = Tenant,
                    DryRun = false,
                    EnforcementEligibleAt = _clock.GetUtcNow().UtcDateTime.AddDays(3),
                },
                _ => null,
            }
        );

        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        await Restricts(0);
        await _twitch.DidNotReceiveWithAnyArgs().UpdateShieldModeStatusAsync(default, default);
        await _twitch.DidNotReceiveWithAnyArgs().BanUserAsync(default, default!, default);
        _bus.EventsOf<RaidWaveSuspectedEvent>().Should().ContainSingle();
        await using AppDbContext db = NewDb();
        (await db.RaidWaveMembers.CountAsync()).Should().Be(20);
        (await new RaidSilenceGate(db).IsSilencedAsync(Tenant, StrangerId(0))).Should().BeFalse();
        ActionRequiredItemDto notice = await SingleNoticeAsync(db);
        notice.MessageKey.Should().Be("attention_raid_wave_watch_only_message");
        notice.Parameters["count"].Should().Be("20");
    }

    [Fact]
    public async Task Spam_defense_switched_off_switches_the_raid_defense_off_too()
    {
        await SetPolicyAsync(
            new()
            {
                BroadcasterId = Tenant,
                IsEnabled = false,
                DryRun = false,
            }
        );

        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        await Restricts(0);
        await using AppDbContext db = NewDb();
        (await db.RaidWaves.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_cleared_flag_on_Twitch_lets_that_viewer_through_and_nobody_else()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);
        await using AppDbContext db = NewDb();
        (await SingleNoticeAsync(db)).Parameters["count"].Should().Be("20");
        SuspiciousUserUpdatedHandler handler = new(
            new LowTrustStatusService(db, _bus, _clock),
            NewService()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Tenant,
                UserId = StrangerId(0),
                UserDisplayName = StrangerLogin(0),
                UserLogin = StrangerLogin(0),
                ModeratorId = "42",
                ModeratorDisplayName = "Mod",
                LowTrustStatus = LowTrustStatuses.None,
            }
        );

        RaidSilenceGate gate = new(db);
        (await gate.IsSilencedAsync(Tenant, StrangerId(0))).Should().BeFalse();
        (await gate.IsSilencedAsync(Tenant, StrangerId(1))).Should().BeTrue();
        ActionRequiredItemDto notice = await SingleNoticeAsync(db);
        notice.MessageKey.Should().Be("attention_raid_wave_held_message");
        notice.Parameters["count"].Should().Be("19");
    }

    [Fact]
    public async Task An_unrelated_line_does_not_keep_shield_mode_on()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        _clock.Advance(TimeSpan.FromMinutes(14));
        await ChatAsync("passerby", VariedLine(1));
        _clock.Advance(TimeSpan.FromMinutes(2));

        (await NewService().CloseQuietWavesAsync()).Should().Be(1);
        await _twitch
            .Received(1)
            .UpdateShieldModeStatusAsync(Tenant, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_held_list_loses_one_released_person_and_is_empty_after_release_all()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        RaidWaveReviewDto held = (await ReviewAsync(Tenant)).Should().ContainSingle().Subject;
        held.WatchOnly.Should().BeFalse();
        held.Accounts.Should().HaveCount(20);
        held.Accounts.Should().OnlyContain(account => account.Sample == HateLine);
        (await ReviewAsync(Guid.CreateVersion7())).Should().BeEmpty();

        await NewService().ReleaseAsync(Tenant, held.Id, StrangerId(0), "mod-1");
        RaidWaveReviewDto rest = (await ReviewAsync(Tenant)).Should().ContainSingle().Subject;
        rest.Accounts.Should().HaveCount(19);
        rest.Accounts.Should().NotContain(account => account.PlatformUserId == StrangerId(0));

        await NewService().ReleaseAllAsync(Tenant, held.Id, "mod-1");
        (await ReviewAsync(Tenant)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_wave_released_one_by_one_is_never_shown_as_watch_only()
    {
        await OpenRaidAsync();
        await PostHateRaidAsync(20);
        Guid waveId = await WaveIdAsync();

        for (int i = 0; i < 20; i++)
            await NewService().ReleaseAsync(Tenant, waveId, StrangerId(i), "mod-1");

        (await ReviewAsync(Tenant)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_watch_only_wave_lists_who_the_bot_saw_for_one_day()
    {
        await SetPolicyAsync(new() { BroadcasterId = Tenant, DryRun = true });
        await OpenRaidAsync();
        await PostHateRaidAsync(20);

        RaidWaveReviewDto seen = (await ReviewAsync(Tenant)).Should().ContainSingle().Subject;
        seen.WatchOnly.Should().BeTrue();
        seen.Accounts.Should().HaveCount(20);

        _clock.Advance(TimeSpan.FromHours(25));
        (await ReviewAsync(Tenant)).Should().BeEmpty();
    }

    private async Task<List<RaidWaveReviewDto>> ReviewAsync(Guid broadcasterId)
    {
        await using AppDbContext db = NewDb();
        return await new RaidWaveReviewService(db, _clock).ListAsync(broadcasterId);
    }

    private async Task SetPolicyAsync(SpamDefensePolicy? policy)
    {
        await using AppDbContext db = NewDb();
        await db.SpamDefensePolicies.ExecuteDeleteAsync();
        if (policy is not null)
            db.SpamDefensePolicies.Add(policy);
        await db.SaveChangesAsync();
    }

    private async Task<ActionRequiredItemDto> SingleNoticeAsync(AppDbContext db)
    {
        Result<List<ActionRequiredItemDto>> notices = await new RaidWaveSource(
            db,
            _clock
        ).GetItemsAsync(Tenant, new HashSet<string>());
        return notices.Value.Should().ContainSingle().Subject;
    }

    private RaidDefenceService NewService()
    {
        AppDbContext db = NewDb();
        return new(db, new(_twitch, _bus), _windows, NewSpamDefense(db), _bus, _clock);
    }

    private SpamDefenseService NewSpamDefense(AppDbContext db) =>
        new(
            db,
            _clock,
            Substitute.For<IModerationService>(),
            new CurrentTenantService(),
            Substitute.For<ITwitchUsersApi>(),
            Substitute.For<IFollowStateService>(),
            new StaffMessageEchoes(db, _clock),
            new OperatorModeratedSenders(
                db,
                SpamDefenseServiceTests.NoModeratedChannels(),
                new MemoryCache(new MemoryCacheOptions())
            ),
            new ActingModeratorResolverService(db, Substitute.For<IModeratorChatReaders>()),
            OwnBanUndoBuilder.Over(db)
        );

    private AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private static string StrangerLogin(int i) => $"x7k2m9q4w{i:D3}";

    private static string StrangerId(int i) => $"stranger-{i}";

    private static readonly string[] Adjectives =
    [
        "lovely",
        "chaotic",
        "cozy",
        "wild",
        "calm",
        "loud",
        "sleepy",
        "shiny",
    ];
    private static readonly string[] Nouns = ["stream", "raid", "game", "evening", "crew"];

    // Letters only: the judge ignores digits, so numbered lines would all read as one line.
    private static string VariedLine(int i) =>
        $"what a {Adjectives[i % Adjectives.Length]} {Nouns[i / Adjectives.Length % Nouns.Length]} today";

    private Task Restricts(int expected)
    {
        if (expected == 0)
            return _twitch
                .DidNotReceiveWithAnyArgs()
                .AddSuspiciousStatusAsync(default, default!, default!);

        return _twitch
            .Received(expected)
            .AddSuspiciousStatusAsync(
                Tenant,
                Arg.Any<string>(),
                "RESTRICTED",
                Arg.Any<CancellationToken>()
            );
    }

    private async Task PostHateRaidAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await ChatAsync(StrangerLogin(i), HateLine, StrangerId(i));
        }
    }

    private async Task<Guid> WaveIdAsync()
    {
        await using AppDbContext db = NewDb();
        return (await db.RaidWaves.SingleAsync()).Id;
    }

    private async Task OpenRaidAsync(int viewers = 250)
    {
        string payload = EventSamplePayloads
            .ByWireName["stream.raid"]
            .Replace("\"viewers\": 250", $"\"viewers\": {viewers}");
        using JsonDocument doc = JsonDocument.Parse(payload);
        CapturingEventBus raidBus = new();
        await new ChannelRaidTranslator(raidBus, _clock).TranslateAsync(
            new EventSubNotification
            {
                MessageId = "msg-1",
                MessageTimestamp = _clock.GetUtcNow(),
                SubscriptionType = "channel.raid",
                SubscriptionVersion = "1",
                SubscriptionId = "test-subscription",
                BroadcasterId = Tenant,
                TwitchBroadcasterUserId = "broadcaster-99",
                Event = doc.RootElement.Clone(),
            }
        );
        RaidEvent raid = raidBus.EventsOf<RaidEvent>().Single();
        await NewService().OpenForRaidAsync(raid);
    }

    private async Task ChatAsync(string login, string text, string? userId = null)
    {
        ChatMessageReceivedEvent message = new()
        {
            BroadcasterId = Tenant,
            MessageId = Guid.NewGuid().ToString(),
            TwitchBroadcasterId = "broadcaster-99",
            UserId = userId ?? $"id-{login}",
            UserDisplayName = login,
            UserLogin = login,
            Message = text,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };
        await NewService().ObserveChatAsync(message);
    }

    private async Task SeedEarlierChatAsync(string userId)
    {
        await using AppDbContext db = NewDb();
        db.ChatMessages.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                BroadcasterId = Tenant,
                UserId = userId,
                Username = userId,
                DisplayName = userId,
                UserType = "viewer",
                Message = "hello a while ago",
                Provider = AuthEnums.Platform.Twitch,
                CreatedAt = _clock.GetUtcNow().UtcDateTime.AddDays(-3),
            }
        );
        await db.SaveChangesAsync();
    }
}
