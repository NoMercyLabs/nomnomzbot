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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Discord;
using NomNomzBot.Infrastructure.Discord.Gateway;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>
/// Drives the real presence service, dispatcher, template engine and dedupe constraint on SQLite with the
/// documented PRESENCE_UPDATE payload; only the Discord REST gateway and the clock are fakes.
/// </summary>
public sealed class DiscordPresenceServiceTests : IDisposable
{
    private const string LiveChannel = "live-channel-1";
    private const string RoleId = "role-live";

    private readonly DiscordSqliteTestDatabase _database = DiscordSqliteTestDatabase.Open();
    private readonly FakeTimeProvider _clock = new(new(2026, 12, 12, 18, 0, 0, TimeSpan.Zero));
    private readonly RecordingGateway _gateway = new();
    private Guid _owner;
    private Guid _connection;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task TwitchLinkedMember_GoingPurple_PostsWithTheOwnersGoLiveRule_AndGetsTheRole()
    {
        await SeedAsync(postLiveMembers: true);

        await HandleAsync(DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch());

        _gateway.Posts.Should().ContainSingle();
        _gateway.Posts[0].ChannelId.Should().Be(LiveChannel);
        _gateway.Posts[0].Message.Content.Should().Be("CoolStreamer is live: Building a bot");
        _gateway
            .RoleAdds.Should()
            .ContainSingle(a =>
                a.GuildId == DiscordGatewayPayloadFixtures.GuildId
                && a.MemberId == DiscordGatewayPayloadFixtures.MemberId
                && a.RoleId == RoleId
            );
        await using DiscordTestDbContext db = _database.NewContext();
        DiscordPresencePost row = await db.DiscordPresencePosts.SingleAsync();
        row.TwitchLogin.Should().Be("coolstreamer");
        row.Status.Should().Be("sent");
        row.RoleApplied.Should().BeTrue();
        row.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task SecondPresenceUpdate_InTheSameStream_PostsNothingNew()
    {
        await SeedAsync(postLiveMembers: true);
        string payload = DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch();

        await HandleAsync(payload);
        await HandleAsync(payload);

        _gateway.Posts.Should().ContainSingle();
        _gateway.RoleAdds.Should().ContainSingle();
    }

    [Fact]
    public async Task NewStream_WithinTenMinutes_IsRateLimited_ButPostsAfterTheWindow()
    {
        await SeedAsync(postLiveMembers: true);
        await HandleAsync(DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch());

        _clock.Advance(TimeSpan.FromMinutes(9));
        await HandleAsync(
            DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch(
                createdAtMs: DiscordGatewayPayloadFixtures.StreamStartedAtMs + 60_000
            )
        );
        _gateway.Posts.Should().ContainSingle("a second stream inside 10 minutes is limited");

        _clock.Advance(TimeSpan.FromMinutes(2));
        await HandleAsync(
            DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch(
                createdAtMs: DiscordGatewayPayloadFixtures.StreamStartedAtMs + 60_000
            )
        );
        _gateway.Posts.Should().HaveCount(2);
    }

    [Fact]
    public async Task SocketFeedWithoutAStartTime_PostsOnce_WhileTheStreamStaysOpen()
    {
        await SeedAsync(postLiveMembers: true);
        DiscordPresenceUpdate update = DiscordPresencePayload.Parse(
            DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch()
        )! with
        {
            StartedAt = null,
        };

        await HandleUpdateAsync(update);
        await HandleUpdateAsync(update);

        _gateway.Posts.Should().ContainSingle();
        _gateway.RoleAdds.Should().ContainSingle();
        await using DiscordTestDbContext db = _database.NewContext();
        (await db.DiscordPresencePosts.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task MemberWithoutATwitchLink_GetsNothing()
    {
        await SeedAsync(postLiveMembers: true);

        await HandleAsync(DiscordGatewayPayloadFixtures.PresenceStreamingOnYouTube());
        await HandleAsync(DiscordGatewayPayloadFixtures.PresencePlayingAGame());

        _gateway.Posts.Should().BeEmpty();
        _gateway.RoleAdds.Should().BeEmpty();
        await using DiscordTestDbContext db = _database.NewContext();
        (await db.DiscordPresencePosts.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task GuildWithPostLiveMembersOff_IgnoresThePresenceFeed()
    {
        await SeedAsync(postLiveMembers: false);

        await HandleAsync(DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch());

        _gateway.Posts.Should().BeEmpty();
        _gateway.RoleAdds.Should().BeEmpty();
    }

    [Fact]
    public async Task MemberStopsStreaming_LosesTheRole_AndTheRowCloses()
    {
        await SeedAsync(postLiveMembers: true);
        await HandleAsync(DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch());

        await HandleAsync(DiscordGatewayPayloadFixtures.PresencePlayingAGame());

        _gateway
            .RoleRemoves.Should()
            .ContainSingle(r =>
                r.MemberId == DiscordGatewayPayloadFixtures.MemberId && r.RoleId == RoleId
            );
        await using DiscordTestDbContext db = _database.NewContext();
        (await db.DiscordPresencePosts.SingleAsync()).EndedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task DiscordRefusesThePost_IsRecordedAsFailed_AndNothingThrows()
    {
        await SeedAsync(postLiveMembers: true);
        _gateway.NextPostResult = Result.Failure<string>(
            "Missing Permissions",
            "DISCORD_FORBIDDEN"
        );

        await HandleAsync(DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch());

        await using DiscordTestDbContext db = _database.NewContext();
        (await db.DiscordPresencePosts.SingleAsync()).Status.Should().Be("failed");
    }

    [Fact]
    public void PayloadParser_ReadsTheStreamingActivity_FromTheDocumentedShape()
    {
        DiscordPresenceUpdate? update = DiscordPresencePayload.Parse(
            DiscordGatewayPayloadFixtures.PresenceStreamingOnTwitch()
        );

        update.Should().NotBeNull();
        update.GuildId.Should().Be(DiscordGatewayPayloadFixtures.GuildId);
        update.UserId.Should().Be(DiscordGatewayPayloadFixtures.MemberId);
        update.TwitchLogin.Should().Be("coolstreamer");
        update.StreamTitle.Should().Be("Building a bot");
        update.GameName.Should().Be("Software and Game Development");
        update
            .StartedAt.Should()
            .Be(
                DateTimeOffset.FromUnixTimeMilliseconds(
                    DiscordGatewayPayloadFixtures.StreamStartedAtMs
                )
            );
    }

    [Fact]
    public void IntentsDisabledStatus_CarriesAVisibleNotice()
    {
        DiscordPresenceStatus status = new();
        status.Current.Notice.Should().BeNull();

        status.Set(DiscordPresenceStatus.IntentsDisabled);

        status.Current.State.Should().Be("intents_disabled");
        status.Current.Notice.Should().Contain("Presence Intent");
    }

    private async Task SeedAsync(bool postLiveMembers)
    {
        _owner = await DiscordTestHarness.SeedChannelAsync(_database);
        _connection = await DiscordTestHarness.SeedActiveConnectionAsync(_database, _owner);
        await DiscordTestHarness.SeedConfigAsync(
            _database,
            _owner,
            _connection,
            "{broadcaster} is live: {title}",
            LiveChannel
        );

        await using DiscordTestDbContext db = _database.NewContext();
        DiscordGuildConnection connection = await db.DiscordGuildConnections.SingleAsync();
        connection.GuildId = DiscordGatewayPayloadFixtures.GuildId;
        connection.PostLiveMembers = postLiveMembers;
        db.DiscordLiveRoleConfigs.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = _owner,
                GuildConnectionId = _connection,
                RoleId = RoleId,
                DiscordMemberId = "owner-member",
                Enabled = true,
            }
        );
        await db.SaveChangesAsync();
    }

    private async Task HandleAsync(string payloadJson) =>
        await HandleUpdateAsync(DiscordPresencePayload.Parse(payloadJson)!);

    private async Task HandleUpdateAsync(DiscordPresenceUpdate update)
    {
        await using DiscordTestDbContext db = _database.NewContext();
        DiscordGuildService guildService = new(
            db,
            new RecordingVault(),
            new DiscordTestUnitOfWork(db),
            new RecordingEventBus(),
            _clock,
            new PipelineStepReferenceScanner(db),
            new RecordingProviderRevocation(),
            _gateway,
            NullLogger<DiscordGuildService>.Instance
        );
        DiscordNotificationDispatcher dispatcher = new(
            db,
            guildService,
            _gateway,
            DiscordTemplateTestSupport.CreateResolver(),
            new RecordingEventBus(),
            _clock
        );
        DiscordPresenceService service = new(
            db,
            dispatcher,
            _gateway,
            new OutboundSanctionAccessor(),
            _clock,
            NullLogger<DiscordPresenceService>.Instance
        );

        await service.HandleAsync(update);
    }
}
