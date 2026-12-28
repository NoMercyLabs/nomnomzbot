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

using System.Globalization;
using NomNomzBot.Application.Games;
using NomNomzBot.Domain.Economy.Enums;

namespace NomNomzBot.Infrastructure.Games.Catalog;

/// <summary>
/// The reference drop-in game (live-games.md §4.1, drop-game.md): the first <c>!drop</c> opens a round
/// with a random target on a 0–100 track; the round stays open <c>round_s</c> (default 90) and every
/// viewer may drop once, free; then it closes on its own and the next <c>!drop</c> after
/// <c>restart_cooldown_s</c> opens the next one. Pure logic — the engine owns every side effect. Config
/// (<c>GameConfig.ConfigJson</c>): <c>win_radius</c> (default 10), <c>spread</c> (default 50).
/// </summary>
public sealed class DropGame : ILiveGame
{
    private const double TrackLength = 100.0;
    private const double DefaultWinRadius = 10.0;
    private const double DefaultSpread = 50.0;
    private const double MinSpread = 10.0;
    private const string WinRadiusKey = "win_radius";
    private const string SpreadKey = "spread";
    private const string InputsKey = "dropInputs";
    private const string GameTypeKey = "gameType";
    private const string DefaultGameType = "parachute";
    private static readonly string[] GameTypes = ["parachute", "seedlingdrop"];

    public string GameKey => "drop_game";

    public LiveGameManifest Manifest { get; } =
        new(
            "Drop Game",
            ["!drop"],
            "drop_game",
            MinPlayers: 1,
            MaxPlayers: 0,
            LobbyWindow: TimeSpan.FromSeconds(90),
            TickInterval: null,
            RequiresEntryFee: false,
            AutoStartOnInput: true,
            Settings:
            [
                new(WinRadiusKey, 1m, (decimal)TrackLength, (decimal)DefaultWinRadius),
                new(SpreadKey, (decimal)MinSpread, (decimal)TrackLength, (decimal)DefaultSpread),
            ]
        );

    public Task<LiveGameTransition> OnStartAsync(LiveGameState state, CancellationToken ct)
    {
        double target = Math.Round(state.Random.NextDouble() * TrackLength, 1);
        double radius = WinRadius(state.Config);
        state.Data["target"] = target;
        state.Data["radius"] = radius;
        return Task.FromResult(
            LiveGameTransition.Push(
                new Dictionary<string, object?>
                {
                    ["kind"] = "round_open",
                    ["target"] = target,
                    ["radius"] = radius,
                    ["gameType"] = PinnedGameType(state),
                    ["lobbySeconds"] = (int)
                        LiveGameTiming.LobbyWindow(Manifest, state.Config.Config).TotalSeconds,
                }
            )
        );
    }

    public Task<LiveGameTransition> OnInputAsync(
        LiveGameState state,
        LiveGameInput input,
        CancellationToken ct
    )
    {
        string dropKey = $"drop:{input.Player.UserId}";
        if (state.Data.ContainsKey(dropKey))
            return Task.FromResult(LiveGameTransition.Ignore());

        double target = (double)state.Data["target"]!;
        double radius = WinRadius(state.Config);
        int dropId =
            state.Data.Keys.Count(k => k.StartsWith("drop:", StringComparison.Ordinal)) + 1;

        // The server decides the result: one seed fixes the spawn and the landing. The overlay only animates.
        ulong seed = state.Random.NextUInt64();
        DropFlightPath path = DropFlight.Compute(
            seed,
            target,
            Spread(state.Config),
            LuckBoost(state, input)
        );
        // The bump simulation decides where this drop finally rests; the seeded landing is its starting point.
        string inputs = AppendInput(state, seed, path);
        IReadOnlyList<DropBumpResult> settled = DropBumpSimulation.Resolve(
            DropBumpSimulation.RoundSeed(state.SessionId),
            ParseInputs(inputs)
        );
        DropBumpResult result = settled[^1];
        double landed = result.FinalTenths / 10.0;
        double distance = Math.Round(Math.Abs(landed - target), 1);
        string seedText = seed.ToString(CultureInfo.InvariantCulture);
        state.Data[dropKey] = landed;
        // Persisted with the round state (GameSession.StateJson), so the result can be recomputed later.
        state.Data[$"dropSeed:{input.Player.UserId}"] = seedText;
        DropImage? image = DropImage.Pick(input);

        return Task.FromResult(
            LiveGameTransition.Push(
                new Dictionary<string, object?>
                {
                    ["kind"] = "drop",
                    ["dropId"] = dropId,
                    ["seed"] = seedText,
                    ["spawnX"] = path.SpawnX,
                    ["landingX"] = landed,
                    ["rawLandingX"] = path.LandingX,
                    ["bumped"] = result.Bumped,
                    ["flightMs"] = DropBumpSimulation.TicksToMs(DropBumpSimulation.FallTicks),
                    ["path"] = result
                        .Path.Select(p => new Dictionary<string, object?>
                        {
                            ["t"] = p.TimeMs,
                            ["x"] = p.XTenths / 10.0,
                        })
                        .ToList(),
                    ["player"] = input.Player.DisplayName,
                    ["landed"] = landed,
                    ["distance"] = distance,
                    ["hit"] = distance <= radius,
                    ["score"] = Score(distance, radius),
                    ["image"] = (image is null) switch
                    {
                        true => null,
                        false => new Dictionary<string, object?>
                        {
                            ["src"] = image.Src,
                            ["round"] = image.Round,
                        },
                    },
                }
            )
        );
    }

    public Task<LiveGameTransition> OnTickAsync(LiveGameState state, CancellationToken ct) =>
        Task.FromResult(LiveGameTransition.Continue());

    public Task<LiveGameResolution> OnResolveAsync(LiveGameState state, CancellationToken ct)
    {
        double target = (double)state.Data["target"]!;
        double radius = WinRadius(state.Config);
        decimal multiplier = state.Config.PayoutMultiplier ?? 2m;

        List<LiveGameAward> awards = [];
        List<Dictionary<string, object?>> results = [];
        foreach (LiveGameParticipant player in state.Participants)
        {
            double landed = state.Data.TryGetValue(
                $"drop:{player.UserId}",
                out object? value
            ) switch
            {
                true => (double)value!,
                false => double.NaN,
            };
            double distance = double.IsNaN(landed) switch
            {
                true => double.MaxValue,
                false => Math.Round(Math.Abs(landed - target), 1),
            };
            bool won = distance <= radius;
            long payout = won ? (long)Math.Round(player.Stake * (double)multiplier) : 0;
            awards.Add(
                new(
                    player.UserId,
                    player.AccountId,
                    player.Stake,
                    won ? GameOutcome.Win : GameOutcome.Lose,
                    payout
                )
            );
            results.Add(
                new()
                {
                    ["player"] = player.DisplayName,
                    ["landed"] = double.IsNaN(landed) ? null : landed,
                    ["distance"] = double.IsNaN(landed) ? null : distance,
                    ["score"] = double.IsNaN(landed) ? null : Score(distance, radius),
                    ["won"] = won,
                    ["payout"] = payout,
                }
            );
        }

        return Task.FromResult(
            new LiveGameResolution(
                awards,
                new Dictionary<string, object?>
                {
                    ["kind"] = "results",
                    ["target"] = target,
                    ["radius"] = radius,
                    ["results"] = results,
                }
            )
        );
    }

    /// <summary>100 on the target center, 0 at the win radius edge or beyond, linear in between.</summary>
    private static int Score(double distance, double radius) =>
        (int)
            Math.Round(
                Math.Max(0.0, 1.0 - distance / radius) * 100.0,
                MidpointRounding.AwayFromZero
            );

    /// <summary>
    /// The one place a luck boost (0 to 1) will plug in (S-DROP-LUCK). No source exists yet, so nobody is
    /// boosted and every drop is a plain seeded roll.
    /// </summary>
    private static double LuckBoost(LiveGameState state, LiveGameInput input) => 0.0;

    /// <summary>
    /// Half width of the landing range in track units; the default is half the track. A saved value below
    /// <see cref="MinSpread"/> is raised to it, so a tiny setting cannot make every drop land on the target.
    /// </summary>
    private static double Spread(GameConfigView config) =>
        LiveGameSettings.NumberOf(config.Config, SpreadKey) switch
        {
            > 0m and { } spread => Math.Max((double)spread, MinSpread),
            _ => DefaultSpread,
        };

    /// <summary>
    /// The round's game type, read once by the engine when the round opened (<c>gameType</c> in the state bag) and
    /// so fixed for the round; anything but a known type means PixelPlush (<c>parachute</c>).
    /// </summary>
    private static string PinnedGameType(LiveGameState state)
    {
        string? type = state.Data.TryGetValue(GameTypeKey, out object? raw) switch
        {
            true => Convert.ToString(raw, CultureInfo.InvariantCulture),
            false => null,
        };
        return (type is not null && GameTypes.Contains(type, StringComparer.Ordinal)) switch
        {
            true => type,
            false => DefaultGameType,
        };
    }

    /// <summary>Adds this drop to the round's ordered input list (<c>seed,spawn,landing;...</c>, tenths) and returns it.</summary>
    private static string AppendInput(LiveGameState state, ulong seed, DropFlightPath path)
    {
        string previous = state.Data.TryGetValue(InputsKey, out object? raw) switch
        {
            true => Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty,
            false => string.Empty,
        };
        string entry = string.Create(
            CultureInfo.InvariantCulture,
            $"{seed},{(int)Math.Round(path.SpawnX * 10.0)},{(int)Math.Round(path.LandingX * 10.0)}"
        );
        string all = previous.Length == 0 ? entry : $"{previous};{entry}";
        state.Data[InputsKey] = all;
        return all;
    }

    private static List<DropBumpInput> ParseInputs(string inputs) =>
        [
            .. inputs
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(e => e.Split(','))
                .Select(p => new DropBumpInput(
                    ulong.Parse(p[0], CultureInfo.InvariantCulture),
                    int.Parse(p[1], CultureInfo.InvariantCulture),
                    int.Parse(p[2], CultureInfo.InvariantCulture)
                )),
        ];

    private static double WinRadius(GameConfigView config) =>
        LiveGameSettings.NumberOf(config.Config, WinRadiusKey) switch
        {
            > 0m and { } radius => (double)radius,
            _ => DefaultWinRadius,
        };
}
