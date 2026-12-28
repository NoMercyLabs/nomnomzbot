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
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Content;

public sealed class ChannelOnboardingBackfillSeederTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Backfill_adds_missing_connections_promotes_only_owner_signed_in_tenants_and_is_idempotent()
    {
        using AuthDbContext db = NewContextWithoutWriter();

        Channel onboarded = await SeedChannelAsync(db, "tw-1", "onboarded", isOnboarded: true);
        Channel ownerSignedIn = await SeedChannelAsync(db, "tw-2", "signedin", isOnboarded: false);
        Channel moderatorOnly = await SeedChannelAsync(db, "tw-3", "modonly", isOnboarded: false);

        // The owner's own Twitch grant, vaulted on their tenant — written only by their sign-in.
        SeedTwitchGrant(db, ownerSignedIn.Id, "tw-2");
        // A grant on the moderator-only tenant from a different Twitch account is no owner evidence.
        SeedTwitchGrant(db, moderatorOnly.Id, "tw-999");
        await db.SaveChangesAsync();

        await RunBackfillAsync(db);
        await AssertBackfilledAsync(db, onboarded, ownerSignedIn, moderatorOnly);

        await RunBackfillAsync(db);
        await AssertBackfilledAsync(db, onboarded, ownerSignedIn, moderatorOnly);
    }

    [Fact]
    public async Task A_revoked_owner_grant_does_not_promote()
    {
        using AuthDbContext db = NewContextWithoutWriter();
        Channel channel = await SeedChannelAsync(db, "tw-4", "revoked", isOnboarded: false);
        SeedTwitchGrant(db, channel.Id, "tw-4", deletedAt: FixedNow.UtcDateTime.AddDays(-1));
        await db.SaveChangesAsync();

        await RunBackfillAsync(db);

        Channel after = await db.Channels.AsNoTracking().SingleAsync();
        after.IsOnboarded.Should().BeFalse();
        AssertOpenedByModerator(await db.PlatformConnections.AsNoTracking().SingleAsync());
    }

    // The interceptor adds the connection with the channel; the previous version, whose rows this repairs, had none.
    private static AuthDbContext NewContextWithoutWriter()
    {
        string database = AuthTestBuilder.SharedDatabase(Guid.NewGuid().ToString());
        return new(
            new DbContextOptionsBuilder<AuthDbContext>()
                .UseSqlite($"{database};Foreign Keys=False")
                .Options
        );
    }

    private static void AssertOpenedByModerator(PlatformConnection connection)
    {
        connection.State.Should().Be(AuthEnums.PlatformConnectionState.OpenedByModerator);
        connection.ConnectedAt.Should().BeNull();
    }

    private static async Task AssertBackfilledAsync(
        AuthDbContext db,
        Channel onboarded,
        Channel ownerSignedIn,
        Channel moderatorOnly
    )
    {
        List<Channel> channels = await db.Channels.AsNoTracking().ToListAsync();
        List<PlatformConnection> connections = await db
            .PlatformConnections.AsNoTracking()
            .ToListAsync();

        connections.Should().HaveCount(3);

        Channel first = channels.Single(c => c.Id == onboarded.Id);
        first.BotJoinedAt.Should().BeNull("a connection backfill does not invent a join time");
        PlatformConnection firstConnection = connections.Single(p => p.ChannelId == onboarded.Id);
        firstConnection.Provider.Should().Be(AuthEnums.Platform.Twitch);
        firstConnection.ExternalChannelId.Should().Be("tw-1");
        firstConnection.DisplayName.Should().Be("Onboarded");
        firstConnection.IsPrimary.Should().BeTrue();

        Channel promoted = channels.Single(c => c.Id == ownerSignedIn.Id);
        promoted.IsOnboarded.Should().BeTrue();
        promoted.BotJoinedAt.Should().Be(FixedNow.UtcDateTime);
        PlatformConnection promotedConnection = connections.Single(p =>
            p.ChannelId == ownerSignedIn.Id
        );
        promotedConnection.ExternalChannelId.Should().Be("tw-2");
        promotedConnection.DisplayName.Should().Be("Signedin");
        promotedConnection.IsPrimary.Should().BeTrue();

        Channel untouched = channels.Single(c => c.Id == moderatorOnly.Id);
        untouched.IsOnboarded.Should().BeFalse();
        untouched.BotJoinedAt.Should().BeNull();
        AssertOpenedByModerator(connections.Single(p => p.ChannelId == moderatorOnly.Id));
    }

    // Mirrors SeedRunner: the seeder leaves its writes tracked and the runner commits them.
    private static async Task RunBackfillAsync(AuthDbContext db)
    {
        await new ChannelOnboardingBackfillSeeder(
            db,
            new FakeTimeProvider(FixedNow),
            NullLogger<ChannelOnboardingBackfillSeeder>.Instance
        ).SeedAsync();
        await db.SaveChangesAsync();
    }

    private static async Task<Channel> SeedChannelAsync(
        AuthDbContext db,
        string twitchId,
        string login,
        bool isOnboarded
    )
    {
        User owner = new()
        {
            TwitchUserId = twitchId,
            Username = login,
            UsernameNormalized = login,
            DisplayName = char.ToUpperInvariant(login[0]) + login[1..],
        };
        Channel channel = new()
        {
            OwnerUserId = owner.Id,
            TwitchChannelId = twitchId,
            ExternalChannelId = twitchId,
            Name = login,
            NameNormalized = login,
            IsOnboarded = isOnboarded,
        };
        db.Users.Add(owner);
        db.Channels.Add(channel);
        await db.SaveChangesAsync();
        return channel;
    }

    private static void SeedTwitchGrant(
        AuthDbContext db,
        Guid channelId,
        string accountId,
        DateTime? deletedAt = null
    ) =>
        db.IntegrationConnections.Add(
            new IntegrationConnection
            {
                BroadcasterId = channelId,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ProviderAccountId = accountId,
                Status = "connected",
                DeletedAt = deletedAt,
            }
        );
}
