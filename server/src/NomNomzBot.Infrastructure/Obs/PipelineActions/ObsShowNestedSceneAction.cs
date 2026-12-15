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
using NomNomzBot.Infrastructure.Obs.Pipeline;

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
            return InvalidParam(ctx, $"'target' must be '{ProgramTarget}' or '{PreviewTarget}'.");

        string? visibleText = Param(ctx, action, "visible");
        if (
            !TryReadVisible(
                ctx,
                action,
                visibleText,
                out bool visible,
                out ActionResult visibleFailure
            )
        )
            return visibleFailure;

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

        Result<ObsLayoutSceneDto> tree = await Obs.GetSceneItemTreeAsync(
            ctx.BroadcasterId,
            host.Value,
            ctx.CancellationToken
        );
        if (tree.IsFailure)
            return FailFrom(ctx, tree, "OBS request failed");

        List<ObsNestedSceneLayer> layers =
        [
            .. ObsNestedSceneLayers.In(tree.Value).Where(layer => layer.Nested == nested),
        ];
        if (layers.Count == 0)
            return Fail(ctx, $"Scene '{nested}' is not a layer of scene '{host.Value}'.");

        return await SetLayersVisibleAsync(ctx, nested, layers, visible);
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

        Result<string> preview = await Obs.GetPreviewSceneAsync(
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        if (preview.IsFailure)
            return preview;

        // Studio Mode can show the same scene in both places; changing it would change the live picture.
        if (scenes.Any(s => s.IsCurrent && s.Name == preview.Value))
            return Result.Failure<string>(
                $"The preview scene '{preview.Value}' is also the scene on air, so changing it would change the live picture.",
                "OBS_PREVIEW_IS_PROGRAM"
            );

        return preview;
    }

    // Each layer is written by its item id in its own scene or group, so no name is looked up a second time. Stops
    // at the first failure.
    private async Task<ActionResult> SetLayersVisibleAsync(
        PipelineExecutionContext ctx,
        string source,
        IReadOnlyList<ObsNestedSceneLayer> layers,
        bool visible
    )
    {
        foreach (ObsNestedSceneLayer layer in layers)
        {
            Result written = await Obs.SetSceneItemEnabledAsync(
                ctx.BroadcasterId,
                layer.Container,
                layer.SceneItemId,
                visible,
                ctx.CancellationToken
            );
            if (written.IsFailure)
                return FailFrom(ctx, written, "OBS request failed");
        }

        string where = string.Join("', '", layers.Select(l => l.Container).Distinct());
        return ActionResult.Success(
            $"source '{source}' {(visible ? "shown" : "hidden")} in '{where}' ({layers.Count} layer(s))"
        );
    }

    // A scene or layer that is not there: the code says "not found". A bad param value uses InvalidParam instead.
    private static ActionResult Fail(PipelineExecutionContext ctx, string message) =>
        FailFrom(ctx, Result.Failure(message, "NOT_FOUND"), message);
}
