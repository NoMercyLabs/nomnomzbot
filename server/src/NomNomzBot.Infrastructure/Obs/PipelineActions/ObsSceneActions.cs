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
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

// Scene + source-visibility actions (obs-control.md §5, Moderator floor).

/// <summary>Switch the program scene. Config: <c>scene</c>.</summary>
public sealed class ObsSwitchSceneAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_switch_scene";

    public override LocalizedText Description => new("pipeline.obs_switch_scene.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "scene",
                PipelineActionFieldKind.ObsScene,
                Required: true,
                Description: new("pipeline.obs_switch_scene.scene.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "scene", out string scene, out ActionResult failure))
            return failure;
        return Map(
            ctx,
            await Obs.SwitchSceneAsync(ctx.BroadcasterId, scene, ctx.CancellationToken),
            $"switched to scene '{scene}'"
        );
    }
}

/// <summary>Set the studio-mode preview scene. Config: <c>scene</c>.</summary>
public sealed class ObsSetPreviewSceneAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_set_preview_scene";

    public override LocalizedText Description => new("pipeline.obs_set_preview_scene.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "scene",
                PipelineActionFieldKind.ObsScene,
                Required: true,
                Description: new("pipeline.obs_set_preview_scene.scene.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "scene", out string scene, out ActionResult failure))
            return failure;
        return Map(
            ctx,
            await Obs.SetPreviewSceneAsync(ctx.BroadcasterId, scene, ctx.CancellationToken),
            $"preview scene set to '{scene}'"
        );
    }
}

/// <summary>Show/hide a source in a scene. Config: <c>scene</c>, <c>source</c>, <c>visible</c>.</summary>
public sealed class ObsSetSourceAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_set_source";

    public override LocalizedText Description => new("pipeline.obs_set_source.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "scene",
                PipelineActionFieldKind.ObsScene,
                Required: true,
                Description: new("pipeline.obs_set_source.scene.help")
            ),
            new(
                "source",
                PipelineActionFieldKind.ObsSceneItem,
                Required: true,
                Description: new("pipeline.obs_set_source.source.help")
            ),
            new(
                "visible",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_set_source.visible.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "scene", out string scene, out ActionResult sceneFailure))
            return sceneFailure;
        if (!TryRequire(ctx, action, "source", out string source, out ActionResult sourceFailure))
            return sourceFailure;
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
        return await SetSourceVisibleAsync(ctx, scene, source, visible);
    }

    // The show-or-hide step for a source in a scene, found by name.
    private async Task<ActionResult> SetSourceVisibleAsync(
        PipelineExecutionContext ctx,
        string scene,
        string source,
        bool visible
    ) =>
        Map(
            ctx,
            await Obs.SetSourceVisibleAsync(
                ctx.BroadcasterId,
                scene,
                source,
                visible,
                ctx.CancellationToken
            ),
            $"source '{source}' {(visible ? "shown" : "hidden")} in '{scene}'"
        );
}

/// <summary>Enable/disable a filter on a source. Config: <c>source</c>, <c>filter</c>, <c>enabled</c>.</summary>
public sealed class ObsFilterAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_filter";

    public override LocalizedText Description => new("pipeline.obs_filter.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "source",
                PipelineActionFieldKind.ObsSceneItem,
                Required: true,
                Description: new("pipeline.obs_filter.source.help")
            ),
            new(
                "filter",
                PipelineActionFieldKind.ObsFilter,
                Required: true,
                Description: new("pipeline.obs_filter.filter.help")
            ),
            new(
                "enabled",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_filter.enabled.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "source", out string source, out ActionResult sourceFailure))
            return sourceFailure;
        if (!TryRequire(ctx, action, "filter", out string filter, out ActionResult filterFailure))
            return filterFailure;
        bool enabled = GetBool(action, "enabled", defaultValue: true);
        return Map(
            ctx,
            await Obs.SetFilterEnabledAsync(
                ctx.BroadcasterId,
                source,
                filter,
                enabled,
                ctx.CancellationToken
            ),
            $"filter '{filter}' {(enabled ? "enabled" : "disabled")} on '{source}'"
        );
    }
}

/// <summary>Set the current transition and/or fire a studio transition. Config: <c>transition?</c>, <c>studio</c>, <c>duration_ms?</c>.</summary>
public sealed class ObsTransitionAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_transition";

    public override LocalizedText Description => new("pipeline.obs_transition.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "transition",
                PipelineActionFieldKind.ObsTransition,
                Description: new("pipeline.obs_transition.transition.help")
            ),
            new(
                "studio",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_transition.studio.help")
            ),
            new(
                "duration_ms",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.obs_transition.duration_ms.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? transition = Param(ctx, action, "transition");
        if (!string.IsNullOrWhiteSpace(transition))
        {
            ActionResult set = Map(
                ctx,
                await Obs.SetCurrentTransitionAsync(
                    ctx.BroadcasterId,
                    transition.Trim(),
                    ctx.CancellationToken
                ),
                $"transition set to '{transition}'"
            );
            if (!set.Succeeded)
                return set;
        }

        if (GetBool(action, "studio"))
        {
            int duration = action.GetInt("duration_ms", -1);
            return Map(
                ctx,
                await Obs.TriggerStudioTransitionAsync(
                    ctx.BroadcasterId,
                    duration > 0 ? duration : null,
                    ctx.CancellationToken
                ),
                "studio transition triggered"
            );
        }
        return string.IsNullOrWhiteSpace(transition) switch
        {
            true => ActionResult.Failure("obs_transition needs 'transition' and/or 'studio: true'"),
            false => ActionResult.Success($"transition set to '{transition}'"),
        };
    }
}
