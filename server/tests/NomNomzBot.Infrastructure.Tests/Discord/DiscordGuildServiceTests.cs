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
using NomNomzBot.Domain.Discord.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Discord;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>
/// Behavior tests for the guild link service (discord.md §3.1). Each proves a consequence: the connection row
/// that lands, the bot token handed to the VAULT (never a plaintext column), the both-opt-in gate, and the
/// linked/unlinked events emitted on consent transitions.
/// </summary>
public sealed class DiscordGuildServiceTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The connection row is written and flushed BEFORE the vault is asked to hold the bot token, all
    /// inside one transaction. When the vault refuses, the service reports a failed Result rather than
    /// throwing — so without the commit guard the transaction would commit and leave a connection that
    /// claims a linked, bot-installed guild whose token was never stored: the dashboard would show a
    /// working Discord link that cannot send a single message.
    /// </summary>
    [Fact]
    public async Task UpsertFromOAuthAsync_WhenTheVaultRefusesTheToken_leaves_no_connection_behind()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingVault vault = new() { StoreTokensFailureCode = "VAULT_UNAVAILABLE" };
        RecordingEventBus bus = new();

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildService service = NewService(db, vault, bus);
            Result<DiscordGuildConnectionDto> result = await service.UpsertFromOAuthAsync(
                channel,
                new(
                    "guild-123",
                    "Cool Server",
                    "bot-access-token",
                    "bot-refresh-token",
                    Clock.GetUtcNow().UtcDateTime.AddDays(7),
                    ["bot", "guilds"],
                    "installer-discord-id"
                )
            );

            result.IsFailure.Should().BeTrue();
            result.ErrorCode.Should().Be("VAULT_UNAVAILABLE");
        }

        await using (DiscordTestDbContext db = database.NewContext())
        {
            db.DiscordGuildConnections.IgnoreQueryFilters()
                .Should()
                .BeEmpty("the connection written before the vault call must roll back with it");
        }

        bus.Published.Should().BeEmpty("a link that never completed may not be announced");
    }

    [Fact]
    public async Task UpsertFromOAuthAsync_CreatesConnection_AndVaultsTheBotToken()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        RecordingVault vault = new();
        RecordingEventBus bus = new();

        DiscordGuildConnectionDto created;
        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildService service = NewService(db, vault, bus);
            Result<DiscordGuildConnectionDto> result = await service.UpsertFromOAuthAsync(
                channel,
                new(
                    "guild-123",
                    "Cool Server",
                    "bot-access-token",
                    "bot-refresh-token",
                    Clock.GetUtcNow().UtcDateTime.AddDays(7),
                    ["bot", "guilds"],
                    "installer-discord-id"
                )
            );

            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
            created = result.Value;
        }

        // The connection row landed with the guild, bot-installed, and server-approved (the install implies it).
        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildConnection stored = await db.DiscordGuildConnections.SingleAsync(c =>
                c.BroadcasterId == channel
            );
            stored.Id.Should().Be(created.Id);
            stored.GuildId.Should().Be("guild-123");
            stored.GuildName.Should().Be("Cool Server");
            stored.BotInstalled.Should().BeTrue();
            stored.ServerConsentStatus.Should().Be("approved");
            stored.ApprovedByDiscordUserId.Should().Be("installer-discord-id");
        }

        // The bot token went to the VAULT (UpsertConnection then StoreTokens) — NOT a plaintext column on the
        // connection row. This is the crypto-shred-ready custody guarantee.
        vault.UpsertedProviders.Should().ContainSingle().Which.Should().Be("discord");
        vault.StoredTokens.Should().ContainSingle();
        vault.StoredTokens[0].AccessToken.Should().Be("bot-access-token");
        vault.StoredTokens[0].RefreshToken.Should().Be("bot-refresh-token");
    }

    // A server that was disconnected is soft-deleted, and the (channel, server) pair stays unique. Adding the bot
    // again must bring that row back instead of inserting a second one, which the database refused with a crash.
    [Fact]
    public async Task UpsertFromOAuthAsync_AfterDisconnect_RestoresTheSameConnection()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid connectionId = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "approved",
            streamerEnabled: true,
            guildId: "guild-again"
        );
        await SeedVaultConnectionAsync(database, channel, "guild-again");
        RecordingVault vault = new();
        RecordingEventBus bus = new();

        await using (DiscordTestDbContext db = database.NewContext())
        {
            await NewService(db, vault, bus).DisconnectAsync(channel, connectionId);
        }

        Result<DiscordGuildConnectionDto> again;
        await using (DiscordTestDbContext db = database.NewContext())
        {
            again = await NewService(db, vault, bus)
                .UpsertFromOAuthAsync(
                    channel,
                    new(
                        "guild-again",
                        "Renamed Server",
                        "new-access-token",
                        "new-refresh-token",
                        Clock.GetUtcNow().UtcDateTime.AddDays(7),
                        ["bot", "guilds"],
                        "installer-discord-id"
                    )
                );
        }

        again.IsSuccess.Should().BeTrue(again.ErrorMessage);
        again.Value.Id.Should().Be(connectionId);

        await using (DiscordTestDbContext db = database.NewContext())
        {
            List<DiscordGuildConnection> rows = await db
                .DiscordGuildConnections.IgnoreQueryFilters()
                .Where(c => c.BroadcasterId == channel)
                .ToListAsync();
            DiscordGuildConnection stored = rows.Should().ContainSingle().Subject;
            stored.DeletedAt.Should().BeNull();
            stored.GuildName.Should().Be("Renamed Server");
            stored.BotInstalled.Should().BeTrue();
        }
    }

    [Fact]
    public async Task SetStreamerEnabled_OnApprovedConnection_ReachesBothOptIn_AndPublishesLinked()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid connectionId = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "approved",
            streamerEnabled: false
        );
        RecordingEventBus bus = new();

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildService service = NewService(db, new(), bus);
            Result result = await service.SetStreamerEnabledAsync(channel, connectionId, true);
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        }

        // Crossing into both-opt-in (approved + enabled) publishes the linked event with the guild details.
        bus.Published.OfType<DiscordGuildLinkedEvent>().Should().ContainSingle();
        DiscordGuildLinkedEvent linked = bus.Published.OfType<DiscordGuildLinkedEvent>().Single();
        linked.GuildConnectionId.Should().Be(connectionId);
        linked.BroadcasterId.Should().Be(channel);

        // And the gate now reports active.
        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildService service = NewService(db, new(), new());
            Result<bool> active = await service.IsLinkActiveAsync(channel, connectionId);
            active.Value.Should().BeTrue();
        }
    }

    [Fact]
    public async Task SetStreamerEnabled_False_BreaksBothOptIn_AndPublishesUnlinked()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid connectionId = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "approved",
            streamerEnabled: true
        );
        RecordingEventBus bus = new();

        await using DiscordTestDbContext db = database.NewContext();
        DiscordGuildService service = NewService(db, new(), bus);
        await service.SetStreamerEnabledAsync(channel, connectionId, false);

        DiscordGuildUnlinkedEvent unlinked = bus
            .Published.OfType<DiscordGuildUnlinkedEvent>()
            .Single();
        unlinked.Reason.Should().Be("streamer_disabled");
        unlinked.GuildConnectionId.Should().Be(connectionId);
    }

    [Fact]
    public async Task DisconnectAsync_SoftDeletesConnection_RevokesVaultToken_AndPublishesUnlinked()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid connectionId = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "approved",
            streamerEnabled: true,
            guildId: "guild-xyz"
        );
        // The vault connection the disconnect must revoke.
        Guid vaultConnectionId = await SeedVaultConnectionAsync(database, channel, "guild-xyz");
        RecordingVault vault = new();
        RecordingEventBus bus = new();
        RecordingProviderRevocation providerRevocation = new(vault);

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildService service = NewService(db, vault, bus, providerRevocation);
            Result result = await service.DisconnectAsync(channel, connectionId);
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        }

        // Discord was told to revoke the bot token first, before the vault removed it.
        providerRevocation
            .Calls.Should()
            .ContainSingle()
            .Which.Should()
            .Be((channel, vaultConnectionId, "discord", 0));

        // The connection is soft-deleted (gone from filtered reads, but the row + DeletedAt survive).
        await using (DiscordTestDbContext db = database.NewContext())
        {
            bool visible = await db.DiscordGuildConnections.AnyAsync(c => c.Id == connectionId);
            visible.Should().BeFalse();
            DiscordGuildConnection stored = await db
                .DiscordGuildConnections.IgnoreQueryFilters()
                .SingleAsync(c => c.Id == connectionId);
            stored.DeletedAt.Should().NotBeNull();
        }

        // The vaulted bot token was revoked (crypto-shred path), and the unlinked event fired.
        vault.RevokedReasons.Should().ContainSingle().Which.Should().Be("discord_disconnected");
        bus.Published.OfType<DiscordGuildUnlinkedEvent>()
            .Single()
            .Reason.Should()
            .Be("disconnected");
    }

    [Fact]
    public async Task IsLinkActiveAsync_RequiresBothApprovedAndEnabled()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid pendingOnly = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "pending",
            streamerEnabled: true,
            guildId: "g1"
        );
        Guid enabledNotApproved = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "pending",
            streamerEnabled: true,
            guildId: "g2"
        );

        await using DiscordTestDbContext db = database.NewContext();
        DiscordGuildService service = NewService(db, new(), new());

        (await service.IsLinkActiveAsync(channel, pendingOnly)).Value.Should().BeFalse();
        (await service.IsLinkActiveAsync(channel, enabledNotApproved)).Value.Should().BeFalse();
    }

    /// <summary>
    /// The only consent path is the Discord OAuth install. A server nobody authorized stays inactive even when the
    /// streamer switches their side on, and the service offers no call that approves a server by a typed id.
    /// </summary>
    [Fact]
    public async Task ServerNobodyAuthorized_StaysInactive_AndNoApproveCallExists()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid unauthorized = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "pending",
            streamerEnabled: false
        );

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildService service = NewService(db, new(), new());
            (await service.SetStreamerEnabledAsync(channel, unauthorized, true))
                .IsSuccess.Should()
                .BeTrue();
            (await service.IsLinkActiveAsync(channel, unauthorized)).Value.Should().BeFalse();
        }

        typeof(IDiscordGuildService)
            .GetMethods()
            .Select(m => m.Name)
            .Should()
            .NotContain(name => name.Contains("ApproveServerConsent"));
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private static DiscordGuildService NewService(
        DiscordTestDbContext db,
        RecordingVault vault,
        RecordingEventBus bus,
        RecordingProviderRevocation? providerRevocation = null,
        RecordingGateway? gateway = null
    ) =>
        new(
            db,
            vault,
            new DiscordTestUnitOfWork(db),
            bus,
            Clock,
            new PipelineStepReferenceScanner(db),
            providerRevocation ?? new RecordingProviderRevocation(),
            gateway ?? new RecordingGateway(),
            NullLogger<DiscordGuildService>.Instance
        );

    // A second server replaces the first: the page shows one server, so the older one may not keep posting.
    [Fact]
    public async Task UpsertFromOAuthAsync_ForAnotherServer_RemovesTheOldLink_AndTakesBackTheLiveRole()
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid oldConnectionId = await SeedConnectionAsync(
            database,
            channel,
            serverConsent: "approved",
            streamerEnabled: true,
            guildId: "guild-old"
        );
        await SeedVaultConnectionAsync(database, channel, "guild-old");
        await using (DiscordTestDbContext db = database.NewContext())
        {
            db.DiscordLiveRoleConfigs.Add(
                new()
                {
                    Id = Guid.CreateVersion7(),
                    BroadcasterId = channel,
                    GuildConnectionId = oldConnectionId,
                    RoleId = "role-live",
                    DiscordMemberId = "member-owner",
                    IsCurrentlyApplied = true,
                }
            );
            await db.SaveChangesAsync();
        }
        RecordingVault vault = new();
        RecordingGateway gateway = new();
        RecordingProviderRevocation providerRevocation = new(vault);

        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordGuildConnectionDto> result = await NewService(
                    db,
                    vault,
                    new RecordingEventBus(),
                    providerRevocation,
                    gateway
                )
                .UpsertFromOAuthAsync(
                    channel,
                    new(
                        "guild-new",
                        "New Server",
                        "new-access-token",
                        "new-refresh-token",
                        Clock.GetUtcNow().UtcDateTime.AddDays(7),
                        ["bot", "guilds"],
                        "installer-discord-id"
                    )
                );
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        }

        await using (DiscordTestDbContext db = database.NewContext())
        {
            (await db.DiscordGuildConnections.Select(c => c.GuildId).ToListAsync())
                .Should()
                .Equal("guild-new");
            (await db.DiscordLiveRoleConfigs.ToListAsync()).Should().BeEmpty();
        }
        gateway.RoleRemoves.Should().Equal(("guild-old", "member-owner", "role-live"));
        vault.RevokedReasons.Should().ContainSingle();
        // Revoking at Discord would end the grant the new server just gave.
        providerRevocation.Calls.Should().BeEmpty();
    }

    // The live role goes to the streamer's own Discord account, found through the Twitch account Discord itself has
    // linked to it: the installer counts as the streamer only when one of their linked Twitch ids is the channel's.
    [Theory]
    [InlineData("12345", "installer-discord-id")]
    [InlineData("99999", null)]
    public async Task UpsertFromOAuthAsync_RecordsTheInstallerOnlyWhenTheirLinkedTwitchIsTheChannel(
        string linkedTwitchId,
        string? expected
    )
    {
        using DiscordSqliteTestDatabase database = DiscordSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);

        await using (DiscordTestDbContext db = database.NewContext())
        {
            Result<DiscordGuildConnectionDto> result = await NewService(
                    db,
                    new RecordingVault(),
                    new RecordingEventBus()
                )
                .UpsertFromOAuthAsync(
                    channel,
                    new(
                        "guild-1",
                        "Cool Server",
                        "bot-access-token",
                        "bot-refresh-token",
                        Clock.GetUtcNow().UtcDateTime.AddDays(7),
                        ["bot", "guilds"],
                        "installer-discord-id",
                        [linkedTwitchId]
                    )
                );
            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        }

        await using (DiscordTestDbContext db = database.NewContext())
        {
            DiscordGuildConnection stored = await db.DiscordGuildConnections.SingleAsync();
            stored.ApprovedByDiscordUserId.Should().Be(expected);
        }
    }

    private static async Task<Guid> SeedChannelAsync(DiscordSqliteTestDatabase database)
    {
        Guid channelId = Guid.CreateVersion7();
        await using DiscordTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
            }
        );
        await db.SaveChangesAsync();
        return channelId;
    }

    private static async Task<Guid> SeedConnectionAsync(
        DiscordSqliteTestDatabase database,
        Guid channel,
        string serverConsent,
        bool streamerEnabled,
        string guildId = "guild-1"
    )
    {
        Guid id = Guid.CreateVersion7();
        await using DiscordTestDbContext db = database.NewContext();
        db.DiscordGuildConnections.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                GuildId = guildId,
                GuildName = "Server",
                BotInstalled = true,
                ServerConsentStatus = serverConsent,
                StreamerEnabled = streamerEnabled,
            }
        );
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<Guid> SeedVaultConnectionAsync(
        DiscordSqliteTestDatabase database,
        Guid channel,
        string guildId
    )
    {
        Guid id = Guid.CreateVersion7();
        await using DiscordTestDbContext db = database.NewContext();
        db.IntegrationConnections.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                Provider = "discord",
                ProviderAccountId = guildId,
                Status = "connected",
            }
        );
        await db.SaveChangesAsync();
        return id;
    }
}
