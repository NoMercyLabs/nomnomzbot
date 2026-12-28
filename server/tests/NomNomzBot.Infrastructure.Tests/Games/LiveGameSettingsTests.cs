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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Games;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Games.Catalog;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Games;

/// <summary>
/// The settings a streamer saves for a live game arrive as the API reads them (System.Text.Json), survive the
/// save, are held to the limits the dashboard is told, and are what the next round runs on.
/// </summary>
public sealed class LiveGameSettingsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000c1");

    private static GameService New(EventStoreTestDbContext db) =>
        new(
            db,
            Substitute.For<ICurrencyAccountService>(),
            Substitute.For<IAgeConsentService>(),
            Substitute.For<IGameRandomizer>(),
            Substitute.For<IEventBus>(),
            TimeProvider.System,
            ShippedLiveGames.Catalog()
        );

    /// <summary>The body of the save, read the way the API reads it.</summary>
    private static UpsertGameConfigRequest Body(string gameType, string config) =>
        JsonSerializer.Deserialize<UpsertGameConfigRequest>(
            $$"""
            {"gameType":"{{gameType}}","category":"minigame","isEnabled":true,"requires18Plus":false,
             "cooldownSeconds":0,"permission":"Everyone","config":{{config}}}
            """,
            JsonSerializerOptions.Web
        )!;

    [Fact]
    public async Task Saved_times_survive_the_save_and_set_the_next_round_and_wait()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        EventStoreTestDbContext db = database.NewContext();

        Result<GameConfigDto> saved = await New(db)
            .UpsertGameAsync(
                Channel,
                Body("drop_game", """{"round_s":45,"restart_cooldown_s":20,"later":{"a":[1]}}""")
            );

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        GameConfig row = db.GameConfigs.Single(game => game.GameType == "drop_game");
        row.ConfigJson.Should().Be("""{"round_s":45,"restart_cooldown_s":20,"later":{"a":[1]}}""");
        LiveGameTiming
            .LobbyWindow(new DropGame().Manifest, saved.Value.Config)
            .Should()
            .Be(TimeSpan.FromSeconds(45));
        LiveGameTiming.RestartCooldown(saved.Value.Config).Should().Be(TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData("""{"round_s":0}""", "round_s")]
    [InlineData("""{"round_s":3601}""", "round_s")]
    [InlineData("""{"round_s":45.5}""", "round_s")]
    [InlineData("""{"restart_cooldown_s":-1}""", "restart_cooldown_s")]
    [InlineData("""{"win_radius":101}""", "win_radius")]
    [InlineData("""{"spread":9}""", "spread")]
    [InlineData("""{"spread":"wide"}""", "spread")]
    public async Task A_setting_outside_its_limits_is_refused_by_name_and_keeps_the_saved_one(
        string config,
        string key
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        EventStoreTestDbContext db = database.NewContext();
        GameService games = New(db);
        await games.UpsertGameAsync(Channel, Body("drop_game", """{"round_s":45}"""));

        Result<GameConfigDto> refused = await games.UpsertGameAsync(
            Channel,
            Body("drop_game", config)
        );

        refused.ErrorCode.Should().Be("VALIDATION_FAILED");
        refused.ErrorMessage.Should().Contain($"'{key}'");
        db.ChangeTracker.Clear();
        db.GameConfigs.Single().ConfigJson.Should().Be("""{"round_s":45}""");
    }

    [Fact]
    public async Task A_stored_value_outside_the_limits_does_not_block_another_change()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        EventStoreTestDbContext db = database.NewContext();
        db.GameConfigs.Add(
            new()
            {
                BroadcasterId = Channel,
                GameType = "drop_game",
                ConfigJson = """{"round_s":7200}""",
            }
        );
        await db.SaveChangesAsync();

        Result<GameConfigDto> saved = await New(db)
            .UpsertGameAsync(Channel, Body("drop_game", """{"round_s":7200}"""));

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        saved.Value.IsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Each_game_lists_exactly_the_settings_it_reads()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();

        IReadOnlyList<GameConfigDto> games = (
            await New(database.NewContext()).ListGamesAsync(Channel)
        ).Value;

        Dictionary<string, string> keys = games.ToDictionary(
            game => game.GameType,
            game => string.Join(",", game.Settings.Select(setting => setting.Key))
        );
        keys.Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["coinflip"] = "",
                    ["dice"] = "",
                    ["slots"] = "",
                    ["raffle"] = "round_s",
                    ["drop_game"] = "round_s,restart_cooldown_s,win_radius,spread",
                }
            );
    }
}
