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
using NomNomzBot.Infrastructure.Economy.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.MediaShare.PipelineActions;

/// <summary>Approves or rejects a media item that waits for review.</summary>
public sealed class MediaReviewAction(
    IMediaShareService media,
    IMediaSharePlaybackService playback,
    IApplicationDbContext db,
    TimeProvider clock
) : ICommandAction
{
    private const string DecisionField = "decision";
    private const string Approve = "approve";
    private const string Reject = "reject";

    private static readonly IReadOnlyList<string> Decisions = [Approve, Reject];

    public string ActionType => "media_review";

    public IReadOnlyList<string> OutputVariables => MediaItemStep.Outputs;

    public LocalizedText Category => new("pipeline.category.media");

    public LocalizedText Description => new("pipeline.media_review.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                DecisionField,
                PipelineActionFieldKind.Enum,
                Required: true,
                Description: new("pipeline.media_review.decision.help"),
                Options: Decisions
            ),
            MediaItemStep.Item(new("pipeline.media_review.media_item.help"), required: false),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string decision = action.GetText(DecisionField);
        if (!Decisions.Contains(decision))
            return ActionResult.Failure(
                $"{ActionType}: choose approve or reject",
                "VALIDATION_FAILED"
            );

        // Once per trigger: "the oldest" is another item the second time.
        string typed = action.GetText(MediaItemStep.ItemField);
        return await db.RunOncePerTriggerAsync(
            clock,
            ctx,
            ActionType,
            $"{decision}:{typed}",
            () => ReviewAsync(ctx, decision, typed)
        );
    }

    private async Task<ActionResult> ReviewAsync(
        PipelineExecutionContext ctx,
        string decision,
        string typed
    )
    {
        Result<Guid> item = await MediaItemStep.FindAsync(
            media,
            ctx,
            typed,
            MediaShareStatus.Pending
        );
        if (item.IsFailure)
            return MediaItemStep.Failed(ActionType, item);

        Guid moderator = await WalletStep.OwnerAsync(db, ctx);
        Result<MediaShareRequestDto> decided = decision switch
        {
            Approve => await media.ApproveAsync(
                ctx.BroadcasterId,
                item.Value,
                moderator,
                ctx.CancellationToken
            ),
            _ => await playback.RejectItemAsync(
                ctx.BroadcasterId,
                item.Value,
                moderator,
                ctx.CancellationToken
            ),
        };
        return decided.IsSuccess switch
        {
            true => MediaItemStep.Done(ctx, $"{decision}:", decided.Value),
            false => MediaItemStep.Failed(ActionType, decided),
        };
    }
}
