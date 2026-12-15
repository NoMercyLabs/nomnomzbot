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
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

/// <summary>
/// Show or hide a nested scene as a layer of the scene that is on air (or, in Studio Mode and by the author's
/// explicit choice, of the preview scene). The nested scene is a scene item of the host scene, so this flips that
/// item and never switches a scene. Config: <c>scene</c>, <c>visible?</c>, <c>target?</c> (<c>program</c> or <c>preview</c>).
/// </summary>
public sealed class ObsShowNestedSceneAction(IObsControlService obs) : ObsActionBase(obs)
{
    private const string ProgramTarget = "program";
    private const string PreviewTarget = "preview";

    public override string ActionType => "obs_show_nested_scene";

    public override LocalizedText Description => new("pipeline.obs_show_nested_scene.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "scene",
                PipelineActionFieldKind.ObsNestedScene,
                Required: true,
                Description: new("pipeline.obs_show_nested_scene.scene.help")
            ),
            new(
                "visible",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_show_nested_scene.visible.help")
            ),
            new(
                "target",
                PipelineActionFieldKind.Enum,
                Options: [ProgramTarget, PreviewTarget],
                Description: new("pipeline.obs_show_nested_scene.target.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "scene", out string nested, out ActionResult failure))
            return failure;

        string target = Param(ctx, action, "target")?.Trim().ToLowerInvariant() switch
        {
            null or "" => ProgramTarget,
            string chosen => chosen,
        };
        if (target is not (ProgramTarget or PreviewTarget))
            return Fail(ctx, $"'target' must be '{ProgramTarget}' or '{PreviewTarget}'.");

        Result<IReadOnlyList<ObsSceneDto>> scenes = await Obs.GetScenesAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (scenes.IsFailure)
            return FailFrom(ctx, scenes, "OBS request failed");
        if (scenes.Value.All(s => s.Name != nested))
            return Fail(ctx, $"Scene '{nested}' does not exist in OBS.");

        Result<string> host = await HostSceneAsync(ctx, target, scenes.Value);
        if (host.IsFailure)
            return FailFrom(ctx, host, "OBS request failed");

        Result<IReadOnlyList<ObsSceneItemDto>> layers = await Obs.GetSceneItemListAsync(
            ctx.BroadcasterId,
            host.Value,
            ctx.CancellationToken
        );
        if (layers.IsFailure)
            return FailFrom(ctx, layers, "OBS request failed");
        if (layers.Value.All(i => i.SourceName != nested))
            return Fail(ctx, $"Scene '{nested}' is not a layer of scene '{host.Value}'.");

        return await SetSourceVisibleAsync(
            ctx,
            host.Value,
            nested,
            GetBool(action, "visible", defaultValue: true)
        );
    }

    // The program choice is the scene on air; the preview choice needs Studio Mode, and never falls back to program.
    private async Task<Result<string>> HostSceneAsync(
        PipelineExecutionContext ctx,
        string target,
        IReadOnlyList<ObsSceneDto> scenes
    )
    {
        if (target == ProgramTarget)
            return scenes.FirstOrDefault(s => s.IsCurrent)?.Name switch
            {
                string name => Result.Success(name),
                null => Result.Failure<string>("OBS reported no scene on air.", "OBS_NO_SCENE"),
            };

        Result<ObsStudioModeStatusDto> studio = await Obs.GetStudioModeEnabledAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (studio.IsFailure)
            return Result.Failure<string>(studio.ErrorMessage!, studio.ErrorCode!);
        if (!studio.Value.Enabled)
            return Result.Failure<string>(
                "Studio Mode is off, so there is no preview scene to change.",
                "OBS_STUDIO_MODE_OFF"
            );

        return await Obs.GetPreviewSceneAsync(ctx.BroadcasterId, ctx.CancellationToken);
    }

    private static ActionResult Fail(PipelineExecutionContext ctx, string message) =>
        FailFrom(ctx, Result.Failure(message, "NOT_FOUND"), message);
}
