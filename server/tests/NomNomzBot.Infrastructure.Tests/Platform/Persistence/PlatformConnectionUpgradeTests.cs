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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The upgrade of a database that the previous version wrote, the rows that version adds while both run, and
/// the way back. The old rows are raw SQL, because the model of today has columns the old tables lack.
/// </summary>
public sealed class PlatformConnectionUpgradeTests
    : IClassFixture<StoreBeforeCompletePlatformConnections>,
        IDisposable
{
    private const string Twitch = AuthEnums.Platform.Twitch;
    private const string Kick = AuthEnums.Platform.Kick;
    private const string YouTube = AuthEnums.Platform.YouTube;

    private static readonly DateTime January = new(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime February = new(2026, 2, 5, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime March = new(2026, 3, 5, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _database;
    private readonly FakeTimeProvider _clock = new(new(March));

    public PlatformConnectionUpgradeTests(StoreBeforeCompletePlatformConnections before) =>
        _database = before.Store.NewCopy();

    public void Dispose() => MigratedStore.Drop(_database);

    [Fact]
    public async Task Every_platform_of_a_streamer_hangs_under_the_main_channel()
    {
        Guid ada = await SeedOwnerAsync();
        Guid adaKick = await SeedChannelAsync(ada, Kick, "ada-kick", January);
        Guid adaTwitch = await SeedChannelAsync(ada, Twitch, "ada-twitch", February);
        await SeedConnectionAsync(adaKick, Kick, "ada-kick");
        await SeedConnectionAsync(adaTwitch, Twitch, "ada-twitch");
        Guid bobKick = await SeedChannelAsync(await SeedOwnerAsync(), Kick, "bob-kick", January);
        Guid cleo = await SeedOwnerAsync();
        Guid cleoYouTube = await SeedChannelAsync(cleo, YouTube, "cleo-youtube", January);
        Guid cleoKick = await SeedChannelAsync(cleo, Kick, "cleo-kick", February);

        await UpgradeAsync();

        Dictionary<string, PlatformConnection> connections = await ConnectionsAsync();
        connections.Should().HaveCount(5);
        connections["ada-twitch"].ShouldStandAlone(adaTwitch);
        connections["ada-kick"].ShouldBeLinked(adaTwitch, adaKick);
        connections["bob-kick"].ShouldStandAlone(bobKick);
        connections["cleo-youtube"].ShouldStandAlone(cleoYouTube);
        connections["cleo-kick"].ShouldBeLinked(cleoYouTube, cleoKick);
    }

    [Fact]
    public async Task A_second_channel_on_one_platform_keeps_its_own_connection()
    {
        Guid owner = await SeedOwnerAsync();
        Guid twitch = await SeedChannelAsync(owner, Twitch, "twitch", March);
        Guid first = await SeedChannelAsync(owner, Kick, "first-kick", January);
        Guid second = await SeedChannelAsync(owner, Kick, "second-kick", February);

        await UpgradeAsync();

        Dictionary<string, PlatformConnection> connections = await ConnectionsAsync();
        connections["first-kick"].ShouldBeLinked(twitch, first);
        connections["second-kick"].ShouldStandAlone(second);
    }

    [Fact]
    public async Task A_deleted_channel_is_never_the_main_one()
    {
        Guid owner = await SeedOwnerAsync();
        Guid twitch = await SeedChannelAsync(owner, Twitch, "twitch", January);
        Guid youTube = await SeedChannelAsync(owner, YouTube, "youtube", February);
        await SeedConnectionAsync(twitch, Twitch, "twitch");
        await ExecuteAsync(
            $"""UPDATE "Channels" SET "DeletedAt" = {March} WHERE "Id" = {twitch}"""
        );

        await UpgradeAsync();

        Dictionary<string, PlatformConnection> connections = await ConnectionsAsync();
        connections["twitch"].ShouldStandAlone(twitch);
        connections["twitch"].DeletedAt.Should().Be(March);
        connections["youtube"].ShouldStandAlone(youTube);
        connections["youtube"].DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task A_connection_takes_every_platform_column_of_its_channel()
    {
        Guid channelId = await SeedChannelAsync(await SeedOwnerAsync(), Twitch, "twitch", January);
        await ExecuteAsync(
            $"""
            UPDATE "Channels" SET "IsLive" = TRUE, "Title" = 'A title', "GameId" = '42', "GameName" = 'A game',
                "Language" = 'nl', "StreamDelay" = 7, "Tags" = '["cozy"]', "ContentLabels" = '["Gambling"]',
                "IsBrandedContent" = TRUE, "BotJoinedAt" = {February}, "BotIsModerator" = TRUE,
                "BotModeratorStatusBotUserId" = '99', "BotModeratorStatusChangedAt" = {February},
                "BotModeratorRemovedAt" = {February}, "BotChoice" = 'own', "RewardsSyncedAt" = {February}
            """
        );

        await UpgradeAsync();

        await using AppDbContext db = MigratedStore.NewDb(_database);
        Channel channel = await db.Channels.AsNoTracking().SingleAsync();
        PlatformConnection connection = await db.PlatformConnections.AsNoTracking().SingleAsync();
        channel.Id.Should().Be(channelId);
        channel.Tags.Should().Equal("cozy");
        connection.ShouldHoldTheColumnsOf(channel);
        connection.DisplayName.Should().Be("The Owner", "Twitch shows the owner's full name");
        connection.State.Should().Be(AuthEnums.PlatformConnectionState.Connected);
        connection.ConnectedAt.Should().Be(February, "the bot joined then");
    }

    [Fact]
    public async Task A_channel_only_a_moderator_opened_is_not_connected()
    {
        await SeedChannelAsync(await SeedOwnerAsync(), Twitch, "twitch", January);
        await ExecuteAsync($"""UPDATE "Channels" SET "IsOnboarded" = FALSE""");

        await UpgradeAsync();

        PlatformConnection connection = (await ConnectionsAsync())["twitch"];
        connection.State.Should().Be(AuthEnums.PlatformConnectionState.OpenedByModerator);
        connection.ConnectedAt.Should().BeNull();
    }

    [Fact]
    public async Task A_connection_no_channel_has_is_retired()
    {
        Guid twitch = await SeedChannelAsync(await SeedOwnerAsync(), Twitch, "twitch", January);
        await SeedConnectionAsync(twitch, Twitch, "twitch");
        await SeedConnectionAsync(twitch, Twitch, "nobody");

        await UpgradeAsync();

        Dictionary<string, PlatformConnection> connections = await ConnectionsAsync();
        connections["nobody"].DeletedAt.Should().NotBeNull();
        connections["twitch"].DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task The_next_start_repairs_what_the_previous_version_added()
    {
        (Guid twitch, Guid kick) = await UpgradeAndLetThePreviousVersionAddKickAsync();

        (await SeedAtStartAsync()).Should().BePositive();

        (await ConnectionsAsync())["kick"].ShouldBeLinked(twitch, kick);
        (await SeedAtStartAsync()).Should().Be(0, "a complete connection does not change");
    }

    [Fact]
    public async Task The_next_save_of_the_channel_repairs_what_the_previous_version_added()
    {
        (Guid twitch, Guid kick) = await UpgradeAndLetThePreviousVersionAddKickAsync();

        await using AppDbContext db = MigratedStore.NewDb(
            _database,
            new PlatformConnectionInterceptor(_clock)
        );
        Channel channel = await db.Channels.SingleAsync(row => row.Id == kick);
        channel.Title = "New title";
        await db.SaveChangesAsync();

        PlatformConnection connection = (await ConnectionsAsync())["kick"];
        connection.ShouldBeLinked(twitch, kick);
        connection.ShouldHoldTheColumnsOf(channel);
    }

    [Fact]
    public async Task The_way_back_gives_a_linked_platform_its_own_channel_and_the_upgrade_runs_again()
    {
        Guid owner = await SeedOwnerAsync();
        Guid twitch = await SeedChannelAsync(owner, Twitch, "twitch", January);
        Guid kick = await SeedChannelAsync(owner, Kick, "kick", February);
        await UpgradeAsync();
        // A retired row may share the platform id of a live one, so the old index cannot come back.
        await SeedConnectionAsync(kick, Kick, "retired");
        await ExecuteAsync(
            $"""
            UPDATE "PlatformConnections" SET "ExternalChannelId" = 'kick', "DeletedAt" = {March}
            WHERE "ExternalChannelId" = 'retired'
            """
        );

        await using (AppDbContext db = MigratedStore.NewDb(_database))
        {
            await db.Database.MigrateAsync(
                MigratedStore.MigrationBefore(db, StoreBeforeCompletePlatformConnections.Migration)
            );
            Guid under = await db
                .Database.SqlQuery<Guid>(
                    $"""
                    SELECT "ChannelId" AS "Value" FROM "PlatformConnections"
                    WHERE "ExternalChannelId" = 'kick' AND "DeletedAt" IS NULL
                    """
                )
                .SingleAsync();
            under.Should().Be(kick);
        }

        await UpgradeAsync();

        await using AppDbContext again = MigratedStore.NewDb(_database);
        PlatformConnection connection = await again
            .PlatformConnections.AsNoTracking()
            .SingleAsync(row => row.ExternalChannelId == "kick" && row.DeletedAt == null);
        connection.ShouldBeLinked(twitch, kick);
    }

    // ─── the previous version ──────────────────────────────────────────────────

    private async Task<(Guid Twitch, Guid Kick)> UpgradeAndLetThePreviousVersionAddKickAsync()
    {
        Guid owner = await SeedOwnerAsync();
        Guid twitch = await SeedChannelAsync(owner, Twitch, "twitch", January);
        await UpgradeAsync();
        Guid kick = await SeedChannelAsync(owner, Kick, "kick", February);
        await SeedConnectionAsync(kick, Kick, "kick");

        PlatformConnection added = (await ConnectionsAsync())["kick"];
        added.ShouldStandAlone(kick);
        added.State.Should().Be(AuthEnums.PlatformConnectionState.Connected);
        added.Tags.Should().BeEmpty();
        added.ContentLabels.Should().BeEmpty();
        return (twitch, kick);
    }

    private async Task<Guid> SeedOwnerAsync()
    {
        Guid id = Guid.CreateVersion7();
        string login = id.ToString();
        await ExecuteAsync(
            $"""
            INSERT INTO "Users"
                ("Id", "Username", "UsernameNormalized", "DisplayName", "Platform", "Type", "IsAnonymized",
                 "IsBot", "IsPlatformPrincipal", "PrivacyOptOutEverywhere", "PronounManualOverride",
                 "RemovesSpamInOwnNameEverywhere", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {login}, {login}, 'The Owner', 'twitch', 'user', FALSE, FALSE, FALSE, FALSE, FALSE,
                    FALSE, {January}, {January})
            """
        );
        return id;
    }

    private async Task<Guid> SeedChannelAsync(
        Guid ownerId,
        string platform,
        string externalId,
        DateTime createdAt
    )
    {
        Guid id = Guid.CreateVersion7();
        string overlayToken = id.ToString();
        await ExecuteAsync(
            $"""
            INSERT INTO "Channels"
                ("Id", "OwnerUserId", "Provider", "ExternalChannelId", "Name", "NameNormalized", "OverlayToken",
                 "Status", "DeploymentMode", "BillingTierKey", "IsOnboarded", "IsLive", "AnnounceOnConnect",
                 "KeepActiveWhileOffline", "IsBrandedContent", "StreamDelay", "ViewerCasualFrom",
                 "ViewerRegularFrom", "ViewerVeteranFrom", "Tags", "ContentLabels", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {ownerId}, {platform}, {externalId}, {externalId}, {externalId}, {overlayToken},
                    'active', 'saas', 'free', TRUE, FALSE, FALSE, FALSE, FALSE, 0, 1, 2, 3, '[]', '[]',
                    {createdAt}, {createdAt})
            """
        );
        return id;
    }

    /// <summary>A connection as the previous version writes it: only the columns that version knows.</summary>
    private Task SeedConnectionAsync(Guid channelId, string platform, string externalId)
    {
        Guid id = Guid.CreateVersion7();
        return ExecuteAsync(
            $"""
            INSERT INTO "PlatformConnections"
                ("Id", "ChannelId", "Provider", "ExternalChannelId", "DisplayName", "IsPrimary", "IsLive",
                 "CreatedAt", "UpdatedAt")
            VALUES ({id}, {channelId}, {platform}, {externalId}, {externalId}, TRUE, FALSE, {January}, {January})
            """
        );
    }

    private async Task ExecuteAsync(FormattableString statement)
    {
        await using AppDbContext db = MigratedStore.NewDb(_database);
        await db.Database.ExecuteSqlInterpolatedAsync(statement);
    }

    // ─── this version ──────────────────────────────────────────────────────────

    private async Task UpgradeAsync()
    {
        await using AppDbContext db = MigratedStore.NewDb(_database);
        await db.Database.MigrateAsync();
    }

    /// <summary>The seeder leaves its writes tracked and <c>SeedRunner</c> saves them; returns how many.</summary>
    private async Task<int> SeedAtStartAsync()
    {
        await using AppDbContext db = MigratedStore.NewDb(_database);
        await new ChannelOnboardingBackfillSeeder(
            db,
            _clock,
            NullLogger<ChannelOnboardingBackfillSeeder>.Instance
        ).SeedAsync();
        return await db.SaveChangesAsync();
    }

    private async Task<Dictionary<string, PlatformConnection>> ConnectionsAsync()
    {
        await using AppDbContext db = MigratedStore.NewDb(_database);
        return await db
            .PlatformConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .ToDictionaryAsync(connection => connection.ExternalChannelId);
    }
}
