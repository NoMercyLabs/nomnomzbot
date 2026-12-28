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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.PipelineActions;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>
/// Pipeline action <c>switch_game</c>: switches one game on or off and keeps its bets, odds and limits.
/// Usage example: { "type": "switch_game", "game_type": "slots", "state": "off" }
/// </summary>
public sealed class SwitchGameAction(IChannelRegistry channels, IGameService games)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_game";

    protected override string Noun => "game";

    protected override string TargetField => "game_type";

    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.GameType;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        Result<GameConfigDto> game = await FindAsync(channel, target, ct);
        return game.IsSuccess switch
        {
            true => Result.Success(new SwitchReading(game.Value.GameType, game.Value.IsEnabled)),
            false => game.ToTyped<SwitchReading>(),
        };
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    )
    {
        Result<GameConfigDto> found = await FindAsync(channel, target, ct);
        if (found.IsFailure)
            return found;

        // The save replaces every setting of the game, so all of them go along.
        GameConfigDto game = found.Value;
        UpsertGameConfigRequest change = new(
            GameType: game.GameType,
            Category: game.Category,
            IsEnabled: on,
            Requires18Plus: game.Requires18Plus,
            MinBet: game.MinBet,
            MaxBet: game.MaxBet,
            HouseEdgePercent: game.HouseEdgePercent,
            WinChancePercent: game.WinChancePercent,
            PayoutMultiplier: game.PayoutMultiplier,
            CooldownSeconds: game.CooldownSeconds,
            MaxPlaysPerStream: game.MaxPlaysPerStream,
            Permission: game.Permission,
            Config: game.Config
        );
        return await games.UpsertGameAsync(channel, change, ct);
    }

    private async Task<Result<GameConfigDto>> FindAsync(
        Guid channel,
        string gameType,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<GameConfigDto>> listed = await games.ListGamesAsync(channel, ct);
        if (listed.IsFailure)
            return listed.ToTyped<GameConfigDto>();

        GameConfigDto? game = listed.Value.FirstOrDefault(candidate =>
            string.Equals(candidate.GameType, gameType, StringComparison.OrdinalIgnoreCase)
        );
        return game switch
        {
            null => Result.Failure<GameConfigDto>("Not found.", "NOT_FOUND"),
            _ => Result.Success(game),
        };
    }
}
