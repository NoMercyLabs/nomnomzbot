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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>The top chatters carry a name people know, on every platform the channel streams to.</summary>
public sealed class RewardsControllerLeaderboardTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000ef001");
    private static readonly Guid TwitchViewer = Guid.Parse("0192a000-0000-7000-8000-0000000ef101");
    private static readonly Guid KickViewer = Guid.Parse("0192a000-0000-7000-8000-0000000ef102");
    private static readonly DateTime At = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public RewardsControllerLeaderboardTests()
    {
        _connection.Open();
        _db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
    }

    [Fact]
    public async Task Names_come_from_the_user_row_and_the_platform_id_shows_only_without_one()
    {
        _db.Users.Add(Person(TwitchViewer, "11", "Bramble"));
        _db.Users.Add(Person(KickViewer, null, "Clover"));
        _db.UserIdentities.Add(
            new()
            {
                UserId = KickViewer,
                Provider = "kick",
                ProviderUserId = "22",
                ProviderUsername = "clover",
                LinkedAt = At,
            }
        );
        AddLines("twitch", "11", 3);
        AddLines("kick", "22", 2);
        AddLines("twitch", "33", 1);
        await _db.SaveChangesAsync();
        RewardsController sut = new(
            Substitute.For<IRewardService>(),
            Substitute.For<IRedemptionTimerService>(),
            _db
        );

        IActionResult result = await sut.GetLeaderboard(Channel.ToString(), CancellationToken.None);

        List<RewardsController.RewardsLeaderboardEntryDto> entries = result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<List<RewardsController.RewardsLeaderboardEntryDto>>>()
            .Which.Data!;
        entries.Select(entry => entry.DisplayName).Should().Equal("Bramble", "Clover", "33");
        entries
            .Select(entry => entry.InternalUserId)
            .Should()
            .Equal(TwitchViewer, KickViewer, null);
    }

    private static User Person(Guid id, string? twitchId, string displayName) =>
        new()
        {
            Id = id,
            TwitchUserId = twitchId,
            Username = displayName.ToLowerInvariant(),
            UsernameNormalized = displayName.ToLowerInvariant(),
            DisplayName = displayName,
        };

    private void AddLines(string provider, string userId, int count)
    {
        for (int line = 0; line < count; line++)
            _db.ChatMessages.Add(
                new ChatMessage
                {
                    Id = $"{provider}-{userId}-{line}",
                    BroadcasterId = Channel,
                    Provider = provider,
                    UserId = userId,
                    Username = "chatter",
                    DisplayName = "Chatter",
                    UserType = "viewer",
                    Message = "hello",
                    CreatedAt = At,
                }
            );
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }
}
