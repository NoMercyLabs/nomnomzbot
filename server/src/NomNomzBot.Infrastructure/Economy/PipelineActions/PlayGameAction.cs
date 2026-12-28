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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Economy.PipelineActions;

/// <summary>
/// Pipeline action <c>play_game</c> (economy.md §6): plays a game for the triggering viewer via
/// <see cref="IGameService"/> (the optional 18+ gate, bet bounds, and cooldown are enforced in the service).
/// Params: <c>game_type</c> (resolved to its config), <c>bet</c> (positive int). The role level is resolved
/// server-side. Writes <c>outcome</c>/<c>payout</c>/<c>net</c>/<c>balance</c> into the pipeline variables.
/// </summary>
public sealed class PlayGameAction(
    IGameService games,
    IRoleResolver roles,
    IUserService users,
    IApplicationDbContext db
) : ICommandAction
{
    public string ActionType => "play_game";

    public IReadOnlyList<string> OutputVariables => ["outcome", "payout", "net", "balance"];

    public LocalizedText Category => new("pipeline.category.economy");

    public LocalizedText Description => new("pipeline.play_game.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "game_type",
                PipelineActionFieldKind.GameType,
                Required: true,
                Description: new("pipeline.play_game.game_type.help")
            ),
            new(
                "bet",
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.play_game.bet.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<Guid> viewer = await users.ResolveTriggeringUserIdAsync(ctx, ActionType);
        if (viewer.IsFailure)
            return ActionResult.Failure(viewer.ErrorMessage ?? "play_game failed.");
        string gameType = action.GetString("game_type") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(gameType))
            return ActionResult.Failure("play_game requires a 'game_type'.");
        int bet = action.GetInt("bet");
        if (bet <= 0)
            return ActionResult.Failure("play_game requires a positive 'bet'.");

        Guid channel = await WalletStep.ChannelAsync(db, ctx);
        Result<IReadOnlyList<GameConfigDto>> list = await games.ListGamesAsync(
            channel,
            ctx.CancellationToken
        );
        if (list.IsFailure)
            return ActionResult.Failure(list.ErrorMessage ?? "play_game failed.");
        GameConfigDto? game = list.Value.FirstOrDefault(g =>
            string.Equals(g.GameType, gameType, StringComparison.OrdinalIgnoreCase)
        );
        if (game is null)
            return ActionResult.Failure($"Unknown game '{gameType}'.");

        Result<int> level = await roles.ResolveEffectiveLevelAsync(
            viewer.Value,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );

        Result<GamePlayResultDto> play = await games.PlayAsync(
            channel,
            new(game.Id, viewer.Value, bet, level.IsSuccess ? level.Value : 0),
            ctx.CancellationToken
        );
        if (play.IsFailure)
            return ActionResult.Failure(play.ErrorMessage ?? "play_game failed.");

        ctx.Variables["outcome"] = play.Value.Outcome;
        ctx.Variables["payout"] = play.Value.PayoutAmount.ToString();
        ctx.Variables["net"] = play.Value.NetResult.ToString();
        ctx.Variables["balance"] = play.Value.BalanceAfter.ToString();
        return ActionResult.Success(play.Value.Outcome);
    }
}
