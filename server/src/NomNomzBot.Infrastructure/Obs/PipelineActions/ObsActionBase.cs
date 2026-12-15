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

using System.Text.Json;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs.Pipeline;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

/// <summary>
/// Shared plumbing for the OBS pipeline actions (obs-control.md §5): <c>{var}</c> resolution against
/// the execution context, the bool/double param readers <see cref="ActionDefinition"/> lacks, and
/// the uniform Result → ActionResult mapping (fail closed; the OBS outcome lands in
/// <c>ctx.Variables["obs.last_error"]</c> on failure so a pipeline can react).
/// </summary>
public abstract class ObsActionBase : ICommandAction
{
    protected ObsActionBase(IObsControlService obs)
    {
        Obs = obs;
    }

    protected IObsControlService Obs { get; }

    public abstract string ActionType { get; }

    public LocalizedText Category => new("pipeline.category.obs");

    public abstract LocalizedText Description { get; }

    public virtual IReadOnlyList<PipelineActionFieldDescriptor> Fields => [];

    public abstract Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    );

    /// <summary>Reads a string param, resolving a whole-value <c>{variable}</c> reference.</summary>
    protected static string? Param(
        PipelineExecutionContext ctx,
        ActionDefinition action,
        string key
    )
    {
        string? raw = action.GetString(key);
        if (raw is not null && raw.StartsWith('{') && raw.EndsWith('}'))
            ctx.Variables.TryGetValue(raw[1..^1], out raw);
        return raw;
    }

    /// <summary>A required string param — empty/missing fails the action.</summary>
    protected static bool TryRequire(
        PipelineExecutionContext ctx,
        ActionDefinition action,
        string key,
        out string value,
        out ActionResult failure
    )
    {
        string? raw = Param(ctx, action, key);
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = string.Empty;
            failure = ActionResult.Failure($"'{key}' is required");
            return false;
        }
        value = raw.Trim();
        failure = ActionResult.Success();
        return true;
    }

    protected static bool GetBool(ActionDefinition action, string key, bool defaultValue = false)
    {
        if (action.Parameters is null || !action.Parameters.TryGetValue(key, out JsonElement elem))
            return defaultValue;
        return elem.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(elem.GetString(), out bool parsed) switch
            {
                true => parsed,
                false => defaultValue,
            },
            _ => defaultValue,
        };
    }

    protected static Application.Obs.Dtos.ObsToggle ParseToggle(string verb) =>
        verb switch
        {
            "start" => Application.Obs.Dtos.ObsToggle.Start,
            "stop" => Application.Obs.Dtos.ObsToggle.Stop,
            _ => Application.Obs.Dtos.ObsToggle.Toggle,
        };

    /// <summary>
    /// The one reading of <c>visible</c> for every action that shows or hides a scene item. An absent value means
    /// shown; a present value must be a clear true or false. The caller reads the param itself
    /// (<c>Param(ctx, action, "visible")</c>, which resolves a whole-value <c>{variable}</c>) and passes it in.
    /// Anything else fails closed, before any write, so a typo never shows a layer on the live stream.
    /// </summary>
    protected static bool TryReadVisible(
        PipelineExecutionContext ctx,
        ActionDefinition action,
        string? resolved,
        out bool visible,
        out ActionResult failure
    )
    {
        visible = true;
        failure = ActionResult.Success();
        bool absent =
            action.Parameters is null
            || !action.Parameters.TryGetValue("visible", out JsonElement element)
            || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;
        if (absent)
            return true;

        if (bool.TryParse(resolved?.Trim(), out visible))
            return true;

        string message =
            $"'visible' must be true or false, not '{action.GetString("visible")}'. Nothing was changed.";
        failure = FailFrom(ctx, Result.Failure(message, "INVALID_PARAM"), message);
        return false;
    }

    /// <summary>The one show-or-hide step for a source in a scene, found by name (obs_set_source).</summary>
    protected async Task<ActionResult> SetSourceVisibleAsync(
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

    /// <summary>
    /// The same show-or-hide step for scene items already read: each is written by its item id in its own scene or
    /// group, so no name is looked up a second time. Stops at the first failure.
    /// </summary>
    protected async Task<ActionResult> SetLayersVisibleAsync(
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

    /// <summary>Maps the service outcome; a failure also lands in <c>obs.last_error</c> for the pipeline.</summary>
    protected static ActionResult Map(PipelineExecutionContext ctx, Result result, string success)
    {
        if (result.IsSuccess)
            return ActionResult.Success(success);
        return FailFrom(ctx, result, "OBS request failed");
    }

    /// <summary>
    /// The one failure mapping for an OBS request that did not run: the message lands in <c>obs.last_error</c>
    /// and the failure keeps the transport's machine code (<c>OBS_NOT_CONNECTED</c>, <c>OBS_BRIDGE_OFFLINE</c>),
    /// so the inbox can fold every failure caused by a missing OBS connection into one notice.
    /// </summary>
    internal static ActionResult FailFrom(
        PipelineExecutionContext ctx,
        Result failed,
        string fallbackMessage
    )
    {
        string message = failed.ErrorMessage ?? fallbackMessage;
        ctx.Variables["obs.last_error"] = message;
        return ActionResult.Failure(message, failed.ErrorCode);
    }
}
