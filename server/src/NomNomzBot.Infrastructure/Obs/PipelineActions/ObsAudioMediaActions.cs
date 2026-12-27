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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

// Audio, media, hotkey, browser, screenshot, replay-clip actions (obs-control.md §5, Moderator floor).

/// <summary>Mute/unmute/toggle an input. Config: <c>input</c>, <c>muted</c> or <c>toggle: true</c>.</summary>
public sealed class ObsInputMuteAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_input_mute";

    public override LocalizedText Description => new("pipeline.obs_input_mute.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "input",
                PipelineActionFieldKind.ObsAudioInput,
                Required: true,
                Description: new("pipeline.obs_input_mute.input.help")
            ),
            new(
                "muted",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_input_mute.muted.help")
            ),
            new(
                "toggle",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_input_mute.toggle.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "input", out string input, out ActionResult failure))
            return failure;
        if (GetBool(action, "toggle"))
            return Map(
                ctx,
                await Obs.ToggleInputMuteAsync(ctx.BroadcasterId, input, ctx.CancellationToken),
                $"toggled mute on '{input}'"
            );
        bool muted = GetBool(action, "muted", defaultValue: true);
        return Map(
            ctx,
            await Obs.SetInputMuteAsync(ctx.BroadcasterId, input, muted, ctx.CancellationToken),
            $"'{input}' {(muted ? "muted" : "unmuted")}"
        );
    }
}

/// <summary>Set an input's volume. Config: <c>input</c>, <c>volume_db</c> XOR <c>volume_mul</c>.</summary>
public sealed class ObsInputVolumeAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_input_volume";

    public override LocalizedText Description => new("pipeline.obs_input_volume.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "input",
                PipelineActionFieldKind.ObsAudioInput,
                Required: true,
                Description: new("pipeline.obs_input_volume.input.help")
            ),
            new(
                "volume_db",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.obs_input_volume.volume_db.help")
            ),
            new(
                "volume_mul",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.obs_input_volume.volume_mul.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "input", out string input, out ActionResult failure))
            return failure;
        double? volumeDb = action.GetDouble("volume_db");
        double? volumeMul = action.GetDouble("volume_mul");
        return Map(
            ctx,
            await Obs.SetInputVolumeAsync(
                ctx.BroadcasterId,
                input,
                volumeDb,
                volumeMul,
                ctx.CancellationToken
            ),
            $"volume set on '{input}'"
        );
    }
}

/// <summary>
/// Set or move the sound delay of an input. Config: <c>input</c>, <c>mode: set|add|subtract</c>, <c>delay_ms</c>
/// (stops at -950 and 20000). A positive delay plays the sound later. Writes <c>{obs.sync_offset}</c>.
/// </summary>
public sealed class ObsInputSyncAction(IObsControlService obs) : ObsActionBase(obs)
{
    private const string DelayVariable = "obs.sync_offset";
    private const string Set = "set";
    private const string Add = "add";
    private const string Subtract = "subtract";

    // The widest move that still means something: from one limit to the other.
    private const int LargestStepMs = ObsSyncOffsetLimits.MaxMs - ObsSyncOffsetLimits.MinMs;

    public override string ActionType => "obs_input_sync";

    public override LocalizedText Description => new("pipeline.obs_input_sync.description");

    public override IReadOnlyList<string> OutputVariables =>
        [.. base.OutputVariables, DelayVariable];

    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "input",
                PipelineActionFieldKind.ObsAudioInput,
                Required: true,
                Description: new("pipeline.obs_input_sync.input.help")
            ),
            new(
                "mode",
                PipelineActionFieldKind.Enum,
                Options: [Set, Add, Subtract],
                Description: new("pipeline.obs_input_sync.mode.help")
            ),
            new(
                "delay_ms",
                PipelineActionFieldKind.Number,
                Required: true,
                Templated: true,
                Description: new("pipeline.obs_input_sync.delay_ms.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "input", out string input, out ActionResult failure))
            return failure;
        if (action.GetDouble("delay_ms") is not { } asked || !double.IsFinite(asked))
            return InvalidParam(
                ctx,
                $"The delay is a number of milliseconds, but this step gives '{action.GetString("delay_ms")}'."
            );

        string mode = Param(ctx, action, "mode")?.Trim().ToLowerInvariant() ?? Set;
        int delayMs = (int)Math.Round(Math.Clamp(asked, -LargestStepMs, LargestStepMs));
        Result<int>? applied = mode switch
        {
            Set or "" => await SetAsync(ctx, input, ObsSyncOffsetLimits.Clamp(asked)),
            Add => await ShiftAsync(ctx, input, delayMs),
            Subtract => await ShiftAsync(ctx, input, -delayMs),
            _ => null,
        };
        if (applied is null)
            return InvalidParam(
                ctx,
                $"This step can set, add or subtract a delay, but it says '{mode}'."
            );

        if (applied.IsSuccess)
            ctx.Variables[DelayVariable] = applied.Value.ToString(CultureInfo.InvariantCulture);
        return Map(ctx, applied, $"delay set on '{input}'");
    }

    private Task<Result<int>> ShiftAsync(
        PipelineExecutionContext ctx,
        string input,
        int changeMs
    ) =>
        Obs.ShiftInputSyncOffsetAsync(ctx.BroadcasterId, input, changeMs, ctx.CancellationToken);

    private async Task<Result<int>> SetAsync(
        PipelineExecutionContext ctx,
        string input,
        int delayMs
    )
    {
        Result written = await Obs.SetInputSyncOffsetAsync(
            ctx.BroadcasterId,
            input,
            delayMs,
            ctx.CancellationToken
        );
        return written.IsSuccess switch
        {
            true => Result.Success(delayMs),
            false => Result.Failure<int>(written.ErrorMessage!, written.ErrorCode!),
        };
    }
}

/// <summary>Drive a media input. Config: <c>input</c>, <c>action: play|pause|stop|restart|next|previous</c>.</summary>
public sealed class ObsMediaAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_media";

    public override LocalizedText Description => new("pipeline.obs_media.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "input",
                PipelineActionFieldKind.ObsInput,
                Required: true,
                Description: new("pipeline.obs_media.input.help")
            ),
            new(
                "action",
                PipelineActionFieldKind.Enum,
                Options: ["play", "pause", "stop", "restart", "next", "previous"],
                Description: new("pipeline.obs_media.action_verb.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "input", out string input, out ActionResult failure))
            return failure;
        string verb = Param(ctx, action, "action")?.Trim().ToLowerInvariant() ?? "play";
        MediaAction media = verb switch
        {
            "play" => MediaAction.Play,
            "pause" => MediaAction.Pause,
            "stop" => MediaAction.Stop,
            "restart" => MediaAction.Restart,
            "next" => MediaAction.Next,
            "previous" => MediaAction.Previous,
            _ => MediaAction.Play,
        };
        return Map(
            ctx,
            await Obs.TriggerMediaAsync(ctx.BroadcasterId, input, media, ctx.CancellationToken),
            $"media '{verb}' on '{input}'"
        );
    }
}

/// <summary>Fire an OBS hotkey by name. Config: <c>hotkey_name</c>.</summary>
public sealed class ObsHotkeyAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_hotkey";

    public override LocalizedText Description => new("pipeline.obs_hotkey.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "hotkey_name",
                PipelineActionFieldKind.ObsHotkey,
                Required: true,
                Description: new("pipeline.obs_hotkey.hotkey_name.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "hotkey_name", out string hotkey, out ActionResult failure))
            return failure;
        return Map(
            ctx,
            await Obs.TriggerHotkeyAsync(ctx.BroadcasterId, hotkey, ctx.CancellationToken),
            $"hotkey '{hotkey}' triggered"
        );
    }
}

/// <summary>Refresh a browser source (no cache). Config: <c>input</c>.</summary>
public sealed class ObsRefreshBrowserAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_refresh_browser";

    public override LocalizedText Description => new("pipeline.obs_refresh_browser.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "input",
                PipelineActionFieldKind.ObsInput,
                Required: true,
                Description: new("pipeline.obs_refresh_browser.input.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "input", out string input, out ActionResult failure))
            return failure;
        return Map(
            ctx,
            await Obs.RefreshBrowserAsync(ctx.BroadcasterId, input, ctx.CancellationToken),
            $"browser source '{input}' refreshed"
        );
    }
}

/// <summary>Screenshot a source; the base64 lands in <c>obs.screenshot</c>. Config: <c>source</c>, <c>format</c>.</summary>
public sealed class ObsScreenshotAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override IReadOnlyList<string> OutputVariables => ["obs.last_error", "obs.screenshot"];

    public override string ActionType => "obs_screenshot";

    public override LocalizedText Description => new("pipeline.obs_screenshot.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "source",
                PipelineActionFieldKind.ObsSceneItem,
                Required: true,
                Description: new("pipeline.obs_screenshot.source.help")
            ),
            new(
                "format",
                PipelineActionFieldKind.Enum,
                Options: ["png", "jpg", "jpeg"],
                Description: new("pipeline.obs_screenshot.format.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "source", out string source, out ActionResult failure))
            return failure;
        string format = Param(ctx, action, "format")?.Trim() ?? "png";
        Application.Common.Models.Result<string> shot = await Obs.ScreenshotAsync(
            ctx.BroadcasterId,
            new(source, format),
            ctx.CancellationToken
        );
        if (shot.IsFailure)
            return FailFrom(ctx, shot, "screenshot failed");
        ctx.Variables["obs.screenshot"] = shot.Value;
        return ActionResult.Success($"screenshot of '{source}' captured");
    }
}

/// <summary>Save the replay buffer (clip it). No config.</summary>
public sealed class ObsSaveReplayAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_save_replay";

    public override LocalizedText Description => new("pipeline.obs_save_replay.description");

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    ) =>
        Map(
            ctx,
            await Obs.SaveReplayBufferAsync(ctx.BroadcasterId, ctx.CancellationToken),
            "replay buffer saved"
        );
}
