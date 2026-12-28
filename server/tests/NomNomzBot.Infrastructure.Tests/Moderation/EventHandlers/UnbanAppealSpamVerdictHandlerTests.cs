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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.EventHandlers;

/// <summary>
/// S-UNBAN-APPEAL-SPAM-VERDICT: an unban appeal is stored, the real spam engine marks it, and nothing is ever
/// banned, timed out or restricted because of it. Runs on SQLite with the real <see cref="SpamDefenseService"/>.
/// </summary>
public sealed class UnbanAppealSpamVerdictHandlerTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _time = new(Now);
    private readonly IModerationService _moderation = Substitute.For<IModerationService>();

    public UnbanAppealSpamVerdictHandlerTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using AppDbContext db = NewDb();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        db.Channels.Add(
            new Channel
            {
                Id = Channel,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "chan-ext",
                Name = "chan",
                NameNormalized = "chan",
            }
        );
        db.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private SpamDefenseService NewSpamDefense(AppDbContext db) =>
        new(
            db,
            _time,
            _moderation,
            new CurrentTenantService(),
            Substitute.For<ITwitchUsersApi>(),
            Substitute.For<IFollowStateService>(),
            new StaffMessageEchoes(db, _time),
            new OperatorModeratedSenders(
                db,
                SpamDefenseServiceTests.NoModeratedChannels(),
                new MemoryCache(new MemoryCacheOptions())
            ),
            new ActingModeratorResolverService(db, Substitute.For<IModeratorChatReaders>()),
            OwnBanUndoBuilder.Over(db)
        );

    private static UnbanRequestCreatedEvent Appeal(string requestId, string text) =>
        new()
        {
            BroadcasterId = Channel,
            RequestId = requestId,
            UserId = "7001",
            UserDisplayName = "BannedBob",
            UserLogin = "bannedbob",
            Text = text,
        };

    private async Task HandleAsync(
        UnbanRequestCreatedEvent appeal,
        ISpamDefenseService? spam = null
    )
    {
        await using AppDbContext db = NewDb();
        await new UnbanAppealSpamVerdictHandler(
            db,
            spam ?? NewSpamDefense(db),
            NullLogger<UnbanAppealSpamVerdictHandler>.Instance
        ).HandleAsync(appeal, CancellationToken.None);
    }

    [Fact]
    public async Task A_spam_appeal_is_stored_with_a_spam_verdict_and_a_reason()
    {
        await HandleAsync(Appeal("req-spam", "Best viewers with streamboo .com"));

        await using AppDbContext read = NewDb();
        UnbanAppeal stored = await read.UnbanAppeals.SingleAsync();
        stored.BroadcasterId.Should().Be(Channel);
        stored.TwitchRequestId.Should().Be("req-spam");
        stored.RequesterTwitchId.Should().Be("7001");
        stored.RequesterLogin.Should().Be("bannedbob");
        stored.Text.Should().Be("Best viewers with streamboo .com");
        stored.Verdict.Should().Be(UnbanAppealVerdict.Spam);
        stored.VerdictReason.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task A_normal_appeal_is_stored_unmarked()
    {
        await HandleAsync(
            Appeal("req-ok", "I was rude last week and I am sorry. Please unban me.")
        );

        await using AppDbContext read = NewDb();
        UnbanAppeal stored = await read.UnbanAppeals.SingleAsync();
        stored.TwitchRequestId.Should().Be("req-ok");
        stored.Text.Should().Be("I was rude last week and I am sorry. Please unban me.");
        stored.Verdict.Should().Be(UnbanAppealVerdict.None);
        stored.VerdictReason.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Best viewers with streamboo .com")]
    [InlineData("I am sorry, please unban me.")]
    public async Task An_appeal_never_causes_a_ban_timeout_or_restriction(string text)
    {
        await HandleAsync(Appeal("req-any", text));

        _moderation.ReceivedCalls().Should().BeEmpty("an appeal must never be acted on");
        await using AppDbContext read = NewDb();
        (await read.UnbanAppeals.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task The_spam_check_leaves_no_acted_on_detection_behind()
    {
        await HandleAsync(Appeal("req-spam", "Best viewers with streamboo .com"));

        await using AppDbContext read = NewDb();
        foreach (SpamDetection detection in await read.SpamDetections.ToListAsync())
        {
            detection.Outcome.Should().Be(SpamOutcome.None, "nothing was done to the viewer");
            detection.WasDryRun.Should().BeTrue();
        }
    }

    [Fact]
    public async Task A_failed_spam_check_still_stores_the_appeal_unmarked()
    {
        ISpamDefenseService broken = Substitute.For<ISpamDefenseService>();
        broken
            .EvaluateAsync(Arg.Any<SpamEvaluationRequest>(), Arg.Any<CancellationToken>())
            .Returns<Task<SpamEvaluationResult?>>(_ =>
                throw new InvalidOperationException("spam engine down")
            );

        await HandleAsync(Appeal("req-down", "please unban me"), broken);

        await using AppDbContext read = NewDb();
        UnbanAppeal stored = await read.UnbanAppeals.SingleAsync();
        stored.Text.Should().Be("please unban me");
        stored.Verdict.Should().Be(UnbanAppealVerdict.None);
    }

    [Fact]
    public async Task The_same_request_delivered_twice_is_stored_once()
    {
        await HandleAsync(Appeal("req-dup", "please unban me"));
        await HandleAsync(Appeal("req-dup", "please unban me"));

        await using AppDbContext read = NewDb();
        (await read.UnbanAppeals.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task The_existing_config_push_still_fires_for_a_new_appeal()
    {
        CapturingEventBus bus = new();

        await new UnbanRequestCreatedConfigPushHandler(bus).HandleAsync(
            Appeal("req-push", "sorry"),
            CancellationToken.None
        );

        ChannelConfigChangedEvent push = bus.EventsOf<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        push.Domain.Should().Be("unban-requests");
        push.EntityId.Should().Be("req-push");
        push.Action.Should().Be("created");
    }
}
