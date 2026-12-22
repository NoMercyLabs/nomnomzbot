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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.RaidDefence;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.DevPlatform;
using NomNomzBot.Infrastructure.Moderation.RaidDefence;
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
        (await NewService().CloseQuietWavesAsync(default)).Should().Be(1);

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
        await _twitch.DidNotReceiveWithAnyArgs().BanUserAsync(default, default!, default, default);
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
        (await gate.IsSilencedAsync(Tenant, StrangerId(0), default)).Should().BeTrue();
        (await gate.IsSilencedAsync(Tenant, "someone-else", default)).Should().BeFalse();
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

        Result<int> released = await NewService().ReleaseAllAsync(Tenant, waveId, "mod-1", default);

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
        (await new RaidSilenceGate(db).IsSilencedAsync(Tenant, StrangerId(0), default))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_viewbot_raid_with_no_chat_triggers_no_action()
    {
        await OpenRaidAsync(viewers: 9001);
        _clock.Advance(TimeSpan.FromMinutes(5));

        await Restricts(0);
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .UpdateShieldModeStatusAsync(default, default, default);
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
        (await new RaidSilenceGate(db).IsSilencedAsync(Tenant, StrangerId(3), default))
            .Should()
            .BeTrue();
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
        Result<int> released = await NewService().ReleaseAllAsync(Tenant, waveId, "mod-1", default);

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

    private RaidDefenceService NewService() =>
        new(NewDb(), new(_twitch, _bus), _windows, _bus, _clock);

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
                .AddSuspiciousStatusAsync(default, default!, default!, default);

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
            },
            default
        );
        RaidEvent raid = raidBus.EventsOf<RaidEvent>().Single();
        await NewService().OpenForRaidAsync(raid, default);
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
        await NewService().ObserveChatAsync(message, default);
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
