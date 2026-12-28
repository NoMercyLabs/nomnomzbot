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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.ViewerData.Services;

namespace NomNomzBot.Infrastructure.ViewerData.PipelineActions;

/// <summary>
/// Pipeline action <c>delete_viewer_data</c>: removes one saved value of one viewer, the triggering viewer when the
/// step names nobody. A value that was not there is a success, so a second run does no harm.
/// </summary>
public sealed class DeleteViewerDataAction(
    IViewerDataService viewerData,
    IUserService users,
    IApplicationDbContext db,
    IMentionTargetResolver mentionTargets
) : ICommandAction
{
    public string ActionType => "delete_viewer_data";

    public LocalizedText Category => new("pipeline.category.viewer_data");

    public LocalizedText Description => new("pipeline.delete_viewer_data.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "key",
                PipelineActionFieldKind.ViewerDataKey,
                Required: true,
                Description: new("pipeline.delete_viewer_data.key.help")
            ),
            new(
                "target",
                PipelineActionFieldKind.TwitchUser,
                Description: new("pipeline.delete_viewer_data.target.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string key = action.GetText("key");
        if (key.Length == 0)
            return ActionResult.Failure(
                "This step has no saved value yet. Choose one in the step.",
                "VALIDATION_FAILED"
            );

        Result<Guid> viewer = await ViewerDataActionSupport.ResolveSubjectAsync(
            users,
            db,
            mentionTargets,
            ctx,
            action,
            ActionType
        );
        if (viewer.IsFailure)
            return ActionResult.Failure(viewer.ErrorMessage!, viewer.ErrorCode);

        Result deleted = await viewerData.DeleteAsync(
            ctx.BroadcasterId,
            viewer.Value,
            key,
            ctx.CancellationToken
        );
        if (deleted.IsFailure && deleted.ErrorCode != "NOT_FOUND")
            return ActionResult.Failure(
                deleted.ErrorMessage ?? "The saved value could not be removed.",
                deleted.ErrorCode
            );

        ctx.Variables[$"viewer.data.{key.ToLowerInvariant()}"] = string.Empty;
        return ActionResult.Success($"'{key}' is empty for this viewer");
    }
}
