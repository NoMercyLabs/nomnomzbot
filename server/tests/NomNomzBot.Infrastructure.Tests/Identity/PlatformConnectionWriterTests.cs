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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Every save of a channel keeps its platform connection in step, on the schema the migrations make, so the
/// unique index on channel and platform counts too.
/// </summary>
public sealed class PlatformConnectionWriterTests : IClassFixture<MigratedStore>, IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _database;
    private readonly Guid _ownerId = Guid.CreateVersion7();
    private readonly FakeTimeProvider _clock = new(new(Start));

    public PlatformConnectionWriterTests(MigratedStore migrated) => _database = migrated.NewCopy();

    public void Dispose() => MigratedStore.Drop(_database);

    [Fact]
    public async Task Every_platform_column_follows_the_channel()
    {
        Guid kick = await AddChannelAsync(AuthEnums.Platform.Kick, "kick");
        await using (AppDbContext db = NewDb())
        {
            Channel channel = await db.Channels.SingleAsync();
            channel.Name = "renamed";
            channel.ExternalChannelId = "kick-2";
            channel.IsLive = true;
            channel.Title = "A title";
            channel.GameId = "42";
            channel.GameName = "A game";
            channel.Language = "nl";
            channel.StreamDelay = 7;
            channel.Tags = ["cozy"];
            channel.ContentLabels = ["Gambling"];
            channel.IsBrandedContent = true;
            channel.BotJoinedAt = Start.AddDays(1);
            channel.BotIsModerator = true;
            channel.BotModeratorStatusBotUserId = "99";
            channel.BotModeratorStatusChangedAt = Start.AddDays(2);
            channel.BotModeratorRemovedAt = Start.AddDays(3);
            channel.BotChoice = "own";
            channel.RewardsSyncedAt = Start.AddDays(4);
            await db.SaveChangesAsync();
        }

        await using AppDbContext after = NewDb();
        Channel saved = await after.Channels.AsNoTracking().SingleAsync();
        ChannelConnectionWriter
            .CopiedColumns.Where(column =>
                Equals(
                    PlatformConnectionAssertions.ColumnOf(new Channel(), column),
                    PlatformConnectionAssertions.ColumnOf(saved, column)
                )
            )
            .Should()
            .Equal([nameof(Channel.DeletedAt)], "this test gives every other column a value");
        PlatformConnection connection = (await ConnectionsAsync()).Should().ContainSingle().Which;
        connection.ShouldHoldTheColumnsOf(saved);
        connection.ShouldStandAlone(kick);
    }

    [Fact]
    public async Task A_twitch_channel_that_comes_later_becomes_the_main_one()
    {
        Guid kick = await AddChannelAsync(AuthEnums.Platform.Kick, "kick");
        (await ConnectionOfAsync(kick)).ShouldStandAlone(kick);

        Guid twitch = await AddChannelAsync(AuthEnums.Platform.Twitch, "twitch");

        (await ConnectionOfAsync(kick)).ShouldBeLinked(twitch, kick);
        (await ConnectionOfAsync(twitch)).ShouldStandAlone(twitch);
        (await ConnectionsAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task A_second_kick_channel_takes_the_place_of_a_deleted_one_until_it_is_restored()
    {
        Guid twitch = await AddChannelAsync(AuthEnums.Platform.Twitch, "twitch");
        Guid first = await AddChannelAsync(AuthEnums.Platform.Kick, "first");
        Guid second = await AddChannelAsync(AuthEnums.Platform.Kick, "second");
        (await ConnectionOfAsync(first)).ShouldBeLinked(twitch, first);
        (await ConnectionOfAsync(second)).ShouldStandAlone(second);

        await DeleteAsync(first);

        PlatformConnection deleted = await ConnectionOfAsync(first);
        deleted.ShouldStandAlone(first);
        deleted.DeletedAt.Should().Be(_clock.GetUtcNow().UtcDateTime);
        (await ConnectionOfAsync(second)).ShouldBeLinked(twitch, second);

        await RestoreAsync(first);

        PlatformConnection restored = await ConnectionOfAsync(first);
        restored.ShouldBeLinked(twitch, first);
        restored.DeletedAt.Should().BeNull();
        (await ConnectionOfAsync(second)).ShouldStandAlone(second);
    }

    [Fact]
    public async Task The_other_platforms_leave_a_deleted_main_channel_and_come_back_with_it()
    {
        Guid twitch = await AddChannelAsync(AuthEnums.Platform.Twitch, "twitch");
        Guid youTube = await AddChannelAsync(AuthEnums.Platform.YouTube, "youtube");
        Guid kick = await AddChannelAsync(AuthEnums.Platform.Kick, "kick");

        await DeleteAsync(twitch);

        (await ConnectionOfAsync(twitch)).DeletedAt.Should().NotBeNull();
        (await ConnectionOfAsync(youTube)).ShouldStandAlone(youTube);
        (await ConnectionOfAsync(kick)).ShouldBeLinked(youTube, kick);

        await RestoreAsync(twitch);

        PlatformConnection main = await ConnectionOfAsync(twitch);
        main.ShouldStandAlone(twitch);
        main.DeletedAt.Should().BeNull();
        (await ConnectionOfAsync(youTube)).ShouldBeLinked(twitch, youTube);
        (await ConnectionOfAsync(kick)).ShouldBeLinked(twitch, kick);
    }

    private AppDbContext NewDb() =>
        MigratedStore.NewDb(
            _database,
            new PlatformConnectionInterceptor(_clock),
            new AuditableEntityInterceptor(_clock)
        );

    // One day apart, so the order in which the channels came is clear.
    private async Task<Guid> AddChannelAsync(string platform, string externalId)
    {
        _clock.Advance(TimeSpan.FromDays(1));
        await using AppDbContext db = NewDb();
        if (!await db.Users.AnyAsync())
            db.Users.Add(
                new()
                {
                    Id = _ownerId,
                    Username = "owner",
                    UsernameNormalized = "owner",
                    DisplayName = "Owner",
                }
            );
        Channel channel = new()
        {
            OwnerUserId = _ownerId,
            Provider = platform,
            ExternalChannelId = externalId,
            Name = externalId,
            NameNormalized = externalId,
            IsOnboarded = true,
        };
        db.Channels.Add(channel);
        await db.SaveChangesAsync();
        return channel.Id;
    }

    private async Task DeleteAsync(Guid channelId)
    {
        await using AppDbContext db = NewDb();
        Result deleted = await DeletedChannelSignInTests
            .BuildChannelService(db, _clock.GetUtcNow().UtcDateTime)
            .DeleteAsync(channelId.ToString());
        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
    }

    private async Task RestoreAsync(Guid channelId)
    {
        await using AppDbContext db = NewDb();
        Result<ChannelRestoredDto> restored = await DeletedChannelSignInTests
            .BuildChannelService(db, _clock.GetUtcNow().UtcDateTime)
            .RestoreAsync(channelId.ToString(), _ownerId);
        restored.IsSuccess.Should().BeTrue(restored.ErrorMessage);
    }

    private async Task<List<PlatformConnection>> ConnectionsAsync()
    {
        await using AppDbContext db = NewDb();
        return await db.PlatformConnections.IgnoreQueryFilters().AsNoTracking().ToListAsync();
    }

    private async Task<PlatformConnection> ConnectionOfAsync(Guid channelId)
    {
        await using AppDbContext db = NewDb();
        return await db
            .PlatformConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .OfChannelRow(channelId)
            .SingleAsync();
    }
}
