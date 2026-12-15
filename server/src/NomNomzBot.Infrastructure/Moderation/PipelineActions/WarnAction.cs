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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

public sealed class WarnAction : ICommandAction
{
    private readonly IPipelineModerationService _moderation;

    public string ActionType => "warn";

    public LocalizedText Category => new("pipeline.category.moderation");

    public LocalizedText Description => new("pipeline.warn.description");
    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "user_id",
                PipelineActionFieldKind.TwitchUser,
                Description: new("pipeline.warn.user_id.help")
            ),
            new(
                "reason",
                PipelineActionFieldKind.Text,
                Required: true,
                Description: new("pipeline.warn.reason.help")
            ),
        ];

    public WarnAction(IPipelineModerationService moderation) => _moderation = moderation;

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string userId =
            action.GetString("user_id")
            ?? ctx.Variables.GetValueOrDefault("target.id")
            ?? ctx.Variables.GetValueOrDefault("user.id")
            ?? string.Empty;

        if (string.IsNullOrEmpty(userId))
            return ActionResult.Failure("warn: user_id not resolved");

        string? reason = action.GetString("reason");
        if (string.IsNullOrWhiteSpace(reason))
            return ActionResult.Failure("warn: reason is required");

        Result<ModerationActionResult> warned = await _moderation.WarnAsync(
            ctx.BroadcasterId,
            userId,
            reason,
            ctx.CancellationToken
        );
        return warned.IsSuccess switch
        {
            true => ActionResult.Success($"Warned {userId}"),
            false => ActionResult.Failure($"warn: {warned.ErrorMessage}"),
        };
    }
}
