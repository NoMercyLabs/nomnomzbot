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
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.MediaShare.PipelineActions;

/// <summary>Moves an approved media item to a new place in the play list.</summary>
public sealed class MediaMoveAction(
    IMediaShareService media,
    IApplicationDbContext db,
    TimeProvider clock
) : ICommandAction
{
    private const string PositionField = "position";

    public string ActionType => "media_move";

    public IReadOnlyList<string> OutputVariables => MediaItemStep.Outputs;

    public LocalizedText Category => new("pipeline.category.media");

    public LocalizedText Description => new("pipeline.media_move.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            MediaItemStep.Item(new("pipeline.media_move.media_item.help"), required: true),
            new(
                PositionField,
                PipelineActionFieldKind.Number,
                Required: true,
                Description: new("pipeline.media_move.position.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string typed = action.GetText(MediaItemStep.ItemField);
        if (typed.Length == 0 || action.GetDouble(PositionField) is not { } wanted)
            return ActionResult.Failure(
                $"{ActionType}: fill in the media item and its new place, from 1",
                "VALIDATION_FAILED"
            );

        // The play list takes a place past its end as the end.
        int position = (int)Math.Clamp(wanted, 1, int.MaxValue);

        // Once per trigger: "place 3" is another item the second time.
        return await db.RunOncePerTriggerAsync(
            clock,
            ctx,
            ActionType,
            $"{position}:{typed}",
            () => MoveAsync(ctx, typed, position)
        );
    }

    private async Task<ActionResult> MoveAsync(
        PipelineExecutionContext ctx,
        string typed,
        int position
    )
    {
        Result<Guid> item = await MediaItemStep.FindAsync(
            media,
            ctx,
            typed,
            MediaShareStatus.Approved
        );
        if (item.IsFailure)
            return MediaItemStep.Failed(ActionType, item);

        Result<MediaShareRequestDto> moved = await media.ReorderAsync(
            ctx.BroadcasterId,
            item.Value,
            position,
            ctx.CancellationToken
        );
        return moved.IsSuccess switch
        {
            true => MediaItemStep.Done(ctx, "moved", moved.Value),
            false => MediaItemStep.Failed(ActionType, moved),
        };
    }
}
