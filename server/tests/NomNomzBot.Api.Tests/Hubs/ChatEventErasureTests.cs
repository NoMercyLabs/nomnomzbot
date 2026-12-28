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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// An erased person never comes back through the event lines of the chat history, not even after the log is rebuilt
/// from the journal, and everybody else's lines stay as they were.
/// </summary>
public sealed class ChatEventErasureTests : IAsyncLifetime
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000e001");
    private static readonly Guid Ana = Guid.Parse("0192a000-0000-7000-8000-00000000e00a");
    private static readonly Guid Bo = Guid.Parse("0192a000-0000-7000-8000-00000000e00b");
    private static readonly DateTimeOffset Noon = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public ChatEventErasureTests() => _db = NewContext();

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await _db.Database.EnsureCreatedAsync();
        await _db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        _db.Users.AddRange(NewUser(Ana, "12", "ana", "Ana"), NewUser(Bo, "123", "bo", "Bo"));
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private AppDbContext NewContext() =>
        new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options,
            Substitute.For<ICurrentTenantService>()
        );

    private static User NewUser(Guid id, string twitchId, string login, string name) =>
        new()
        {
            Id = id,
            TwitchUserId = twitchId,
            Username = login,
            UsernameNormalized = login,
            DisplayName = name,
        };

    private static FollowEvent Follow(
        string userId,
        string name,
        string provider = AuthEnums.Platform.Twitch
    ) =>
        new()
        {
            BroadcasterId = Channel,
            OccurredAt = Noon,
            Provider = provider,
            UserId = userId,
            UserDisplayName = name,
            UserLogin = name.ToLowerInvariant(),
            FollowedAt = Noon,
        };

    private async Task StoreAsync(string id, string type, string data, Guid? userId = null)
    {
        _db.ChannelEvents.Add(
            new()
            {
                Id = id,
                ChannelId = Channel,
                UserId = userId,
                Type = type,
                Data = data,
            }
        );
        await _db.SaveChangesAsync();
    }

    private async Task EraseAnaAsync()
    {
        ISubjectKeyService keys = Substitute.For<ISubjectKeyService>();
        keys.ResolveSubjectKeysAsync(Guid.Empty, string.Empty)
            .ReturnsForAnyArgs(Result.Success<IReadOnlyList<Guid>>([]));
        ErasureService erasure = new(
            _db,
            new UnitOfWork(_db),
            Substitute.For<IIntegrationTokenVault>(),
            keys,
            Substitute.For<IConsentService>(),
            Substitute.For<ISessionRevocationService>(),
            Substitute.For<IEventBus>(),
            [],
            Substitute.For<IRunOnceGuard>(),
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );

        Result<ErasureRequestDto> erased = await erasure.RequestErasureAsync(
            new(Ana, null, "self_service", "deployment")
        );

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        _db.ChangeTracker.Clear();
    }

    private Task<List<DashboardChatMessageDto>> ReadAsync(
        ChatAudience audience = ChatAudience.Team
    ) => TestChatEventHistory.On(_db).MergeAsync(Channel, [], 50, audience, CancellationToken.None);

    private Task<ChannelEvent> RowAsync(string id) =>
        _db.ChannelEvents.AsNoTracking().SingleAsync(row => row.Id == id);

    [Theory]
    [InlineData(ChatAudience.Team)]
    [InlineData(ChatAudience.Viewers)]
    public async Task An_erased_person_is_gone_and_the_other_line_stays(ChatAudience audience)
    {
        await ChatEventWriters.Journal(
            _db,
            new CheerEvent
            {
                BroadcasterId = Channel,
                OccurredAt = Noon,
                UserId = "12",
                UserDisplayName = "Ana",
                Bits = 500,
                Message = "Cheer500 nice",
                IsAnonymous = false,
            }
        );
        // Bo's id starts with Ana's: only the whole id may match.
        await ChatEventWriters.Journal(
            _db,
            new CheerEvent
            {
                BroadcasterId = Channel,
                OccurredAt = Noon.AddMinutes(1),
                UserId = "123",
                UserDisplayName = "Bo",
                Bits = 100,
                Message = "Cheer100 hi",
                IsAnonymous = false,
            }
        );

        await EraseAnaAsync();

        List<DashboardChatMessageDto> lines = await ReadAsync(audience);
        lines.Should().HaveCount(2);
        lines[0].UserId.Should().BeEmpty();
        lines[0].DisplayName.Should().Be("Anonymous");
        lines[0].Username.Should().Be("Anonymous");
        lines[0].Event!.Amount.Should().Be(500, "the stream's counts must not change");
        lines[1].UserId.Should().Be("123");
        lines[1].DisplayName.Should().Be("Bo");
    }

    [Fact]
    public async Task An_alert_row_loses_its_names_links_and_own_words()
    {
        const string data = """
            {"user":"Ana","user.id":"12","user.name":"ana","user.link":"https://twitch.tv/ana",
             "message":"hi, I am Ana","tier":"1000","months":"7","occurredAt":"2026-12-20T12:00:00Z"}
            """;
        await StoreAsync("alert-1", "channel.subscription.message", data, Ana);

        await EraseAnaAsync();

        ChannelEvent row = await RowAsync("alert-1");
        row.UserId.Should().BeNull();
        row.Type.Should().Be("channel.subscription.message");
        row.Data.Should().NotContainEquivalentOf("ana").And.NotContain("\"12\"");
        DashboardChatMessageDto line = (await ReadAsync()).Should().ContainSingle().Subject;
        line.DisplayName.Should().Be("Anonymous");
        line.Event!.Months.Should().Be(7);
        DateTimeOffset.Parse(line.Timestamp).Should().Be(Noon);
    }

    [Fact]
    public async Task A_linked_youtube_account_is_erased_on_its_own_platform_only()
    {
        _db.UserIdentities.Add(
            new()
            {
                UserId = Ana,
                Provider = AuthEnums.Platform.YouTube,
                ProviderUserId = "UC-ana",
                ProviderUsername = "ana",
            }
        );
        await _db.SaveChangesAsync();
        FollowEvent linked = Follow("UC-ana", "Ana on YouTube", AuthEnums.Platform.YouTube);
        // The same number on another platform is somebody else.
        FollowEvent stranger = Follow("12", "Stranger", AuthEnums.Platform.Kick);
        await ChatEventWriters.Journal(_db, linked);
        await ChatEventWriters.Journal(_db, stranger);

        await EraseAnaAsync();

        (await RowAsync(linked.EventId.ToString())).Data.Should().NotContainEquivalentOf("ana on");
        (await RowAsync(stranger.EventId.ToString())).Data.Should().Contain("Stranger");
    }

    [Fact]
    public async Task A_row_of_two_people_keeps_the_other_person()
    {
        GiftSubscriptionReceivedEvent gift = new()
        {
            BroadcasterId = Channel,
            OccurredAt = Noon,
            RecipientUserId = "12",
            RecipientDisplayName = "Ana",
            GifterUserId = "123",
            GifterDisplayName = "Bo",
            Tier = "1000",
            IsAnonymous = false,
        };
        await ChatEventWriters.Journal(_db, gift);

        await EraseAnaAsync();

        ChannelEventData data = ChannelEventData.Parse(
            (await RowAsync(gift.EventId.ToString())).Data
        );
        data.Text("recipientUserId", "recipientDisplayName").Should().BeNull();
        data.Text("actorTwitchUserId", "actorLogin", "actorDisplay").Should().BeNull();
        data.Text("gifterUserId").Should().Be("123");
        data.Text("gifterDisplayName").Should().Be("Bo");
        data.Flag("isAnonymous").Should().BeFalse("the gifter did not hide");
    }

    [Fact]
    public async Task A_shoutout_that_still_waits_for_the_person_is_dropped()
    {
        await StoreAsync(
            "pending-1",
            "bot.shoutout.auto-pending",
            """{"UserId":"12","DisplayName":"Ana"}"""
        );
        await StoreAsync(
            "pending-2",
            "bot.shoutout.auto-pending",
            """{"UserId":"123","DisplayName":"Bo"}"""
        );

        await EraseAnaAsync();

        List<string> left = await _db.ChannelEvents.Select(row => row.Id).ToListAsync();
        left.Should().Equal("pending-2");
    }

    [Fact]
    public async Task A_rebuild_from_the_journal_does_not_write_the_name_back()
    {
        FollowEvent ana = Follow("12", "Ana");
        FollowEvent bo = Follow("123", "Bo");
        await ChatEventWriters.Journal(_db, ana);
        await ChatEventWriters.Journal(_db, bo);
        await EraseAnaAsync();

        Result reset = await new TwitchChannelEventLogProjection(_db).ResetAsync(Channel);
        reset.IsSuccess.Should().BeTrue(reset.ErrorMessage);
        await ChatEventWriters.Journal(_db, ana);
        await ChatEventWriters.Journal(_db, bo);

        List<DashboardChatMessageDto> lines = await ReadAsync();
        lines.Select(line => line.DisplayName).Should().BeEquivalentTo("Anonymous", "Bo");
        lines.Select(line => line.UserId).Should().BeEquivalentTo(string.Empty, "123");
    }
}
