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
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Music.PipelineActions;

/// <summary>
/// Puts songs back that were taken out of the queue in the last two minutes: the one with the given code, or
/// everything the newest removal took out.
///
/// Usage example:
///   { "type": "song_restore" }
/// </summary>
public sealed class SongRestoreAction(ISongRequestQueueEditor editor) : ICommandAction
{
    public string ActionType => "song_restore";

    public LocalizedText Category => new("pipeline.category.music");

    public LocalizedText Description => new("pipeline.song_restore.description");

    public IReadOnlyList<string> OutputVariables => ["song.restored"];

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "song",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.song_restore.song.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? code = action.GetString("song");
        Result<int> restored = await RestoreAsync(ctx, code);
        if (restored.IsFailure)
            return ActionResult.Failure(
                restored.ErrorMessage ?? "The song could not be put back.",
                restored.ErrorCode
            );

        ctx.Variables["song.restored"] = restored.Value.ToString();
        return ActionResult.Success($"put back {restored.Value} song(s)");
    }

    private async Task<Result<int>> RestoreAsync(PipelineExecutionContext ctx, string? code)
    {
        string broadcasterId = ctx.BroadcasterId.ToString();
        if (string.IsNullOrWhiteSpace(code))
            return await editor.RestoreNewestAsync(broadcasterId, ctx.CancellationToken);

        Result one = await editor.RestoreAsync(broadcasterId, code, ctx.CancellationToken);
        return one.WithValue(1);
    }
}
