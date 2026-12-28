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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Infrastructure.Economy.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.MediaShare.PipelineActions;

/// <summary>Removes a media item, the same way the Media share page does.</summary>
public sealed class MediaRemoveAction(
    IMediaShareService media,
    IMediaSharePlaybackService playback,
    IApplicationDbContext db,
    TimeProvider clock
) : ICommandAction
{
    public string ActionType => "media_remove";

    public IReadOnlyList<string> OutputVariables => MediaItemStep.Outputs;

    public LocalizedText Category => new("pipeline.category.media");

    public LocalizedText Description => new("pipeline.media_remove.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [MediaItemStep.Item(new("pipeline.media_remove.media_item.help"), required: true)];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string typed = action.GetText(MediaItemStep.ItemField);
        if (typed.Length == 0)
            return ActionResult.Failure(
                $"{ActionType}: fill in the media item",
                "VALIDATION_FAILED"
            );

        // Once per trigger: "place 1" is another item the second time.
        return await db.RunOncePerTriggerAsync(
            clock,
            ctx,
            ActionType,
            typed,
            () => RemoveAsync(ctx, typed)
        );
    }

    private async Task<ActionResult> RemoveAsync(PipelineExecutionContext ctx, string typed)
    {
        Result<Guid> item = await MediaItemStep.FindAsync(
            media,
            ctx,
            typed,
            MediaShareStatus.Approved
        );
        if (item.IsFailure)
            return MediaItemStep.Failed(ActionType, item);

        // The playback service, so that an item on stream leaves it too.
        Result<MediaShareRequestDto> removed = await playback.RejectItemAsync(
            ctx.BroadcasterId,
            item.Value,
            await WalletStep.OwnerAsync(db, ctx),
            ctx.CancellationToken
        );
        return removed.IsSuccess switch
        {
            true => MediaItemStep.Done(ctx, "removed", removed.Value),
            false => MediaItemStep.Failed(ActionType, removed),
        };
    }
}
