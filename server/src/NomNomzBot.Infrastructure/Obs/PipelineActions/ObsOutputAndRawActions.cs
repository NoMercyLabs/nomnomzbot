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
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Raids;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

// Output-control + raw pass-through actions (obs-control.md §5, Broadcaster floor in the palette).

/// <summary>Recording control. Config: <c>action: start|stop|toggle|pause|resume|split</c>.</summary>
public sealed class ObsRecordingAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_recording";

    public override LocalizedText Description => new("pipeline.obs_recording.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "action",
                PipelineActionFieldKind.Enum,
                Options: ["start", "stop", "toggle", "pause", "resume", "split"],
                Description: new("pipeline.obs_recording.action_verb.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string verb = Param(ctx, action, "action")?.Trim().ToLowerInvariant() ?? "toggle";
        RecordAction record = verb switch
        {
            "start" => RecordAction.Start,
            "stop" => RecordAction.Stop,
            "pause" => RecordAction.Pause,
            "resume" => RecordAction.Resume,
            "split" => RecordAction.Split,
            _ => RecordAction.Toggle,
        };
        return Map(
            ctx,
            await Obs.SetRecordingAsync(ctx.BroadcasterId, record, ctx.CancellationToken),
            $"recording {verb}"
        );
    }
}

/// <summary>Streaming control. Config: <c>action: start|stop|toggle</c>. A stop during a started raid waits for its commit.</summary>
public sealed class ObsStreamingAction(
    IObsControlService obs,
    IOutgoingRaidStreamGate raids,
    MainChannelLookup mainChannel
) : ObsActionBase(obs)
{
    public override string ActionType => "obs_streaming";

    public override LocalizedText Description => new("pipeline.obs_streaming.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "action",
                PipelineActionFieldKind.Enum,
                Options: ["start", "stop", "toggle"],
                Description: new("pipeline.obs_streaming.action_verb.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string verb = Param(ctx, action, "action")?.Trim().ToLowerInvariant() ?? "toggle";
        ObsToggle toggle = ParseToggle(verb);
        bool endsStream = RaidHeldStreamStop.EndsStream(toggle);
        if (
            endsStream && await RaidHeldStreamStop.SkipAsync(raids, mainChannel, ctx) is { } skipped
        )
            return skipped;

        Result result = await Obs.SetStreamingAsync(
            ctx.BroadcasterId,
            toggle,
            ctx.CancellationToken
        );
        if (endsStream && result.IsSuccess)
            await RaidHeldStreamStop.StoppedAsync(raids, mainChannel, ctx);
        return Map(ctx, result, $"streaming {verb}");
    }
}

/// <summary>Replay-buffer output control. Config: <c>action: start|stop|toggle</c>.</summary>
public sealed class ObsReplayBufferAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_replay_buffer";

    public override LocalizedText Description => new("pipeline.obs_replay_buffer.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "action",
                PipelineActionFieldKind.Enum,
                Options: ["start", "stop", "toggle"],
                Description: new("pipeline.obs_replay_buffer.action_verb.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string verb = Param(ctx, action, "action")?.Trim().ToLowerInvariant() ?? "toggle";
        return Map(
            ctx,
            await Obs.SetReplayBufferAsync(
                ctx.BroadcasterId,
                ParseToggle(verb),
                ctx.CancellationToken
            ),
            $"replay buffer {verb}"
        );
    }
}

/// <summary>Virtual-cam control. Config: <c>action: start|stop|toggle</c>.</summary>
public sealed class ObsVirtualCamAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_virtual_cam";

    public override LocalizedText Description => new("pipeline.obs_virtual_cam.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "action",
                PipelineActionFieldKind.Enum,
                Options: ["start", "stop", "toggle"],
                Description: new("pipeline.obs_virtual_cam.action_verb.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string verb = Param(ctx, action, "action")?.Trim().ToLowerInvariant() ?? "toggle";
        return Map(
            ctx,
            await Obs.SetVirtualCamAsync(
                ctx.BroadcasterId,
                ParseToggle(verb),
                ctx.CancellationToken
            ),
            $"virtual cam {verb}"
        );
    }
}

/// <summary>Raw OBS-WS request. Config: <c>request_type</c>, <c>request_data</c> (JSON object). A stream stop during a started raid waits for its commit.</summary>
public sealed class ObsRequestAction(
    IObsControlService obs,
    IOutgoingRaidStreamGate raids,
    MainChannelLookup mainChannel
) : ObsActionBase(obs)
{
    public override string ActionType => "obs_request";

    public override IReadOnlyList<string> OutputVariables => ["obs.last_error", "obs.response"];

    public override LocalizedText Description => new("pipeline.obs_request.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "request_type",
                PipelineActionFieldKind.Text,
                Required: true,
                Description: new("pipeline.obs_request.request_type.help")
            ),
            new(
                "request_data",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.obs_request.request_data.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "request_type", out string type, out ActionResult failure))
            return failure;
        bool endsStream = RaidHeldStreamStop.EndsStream(type);
        if (
            endsStream && await RaidHeldStreamStop.SkipAsync(raids, mainChannel, ctx) is { } skipped
        )
            return skipped;

        Result<ObsResponse> response = await Obs.RequestAsync(
            ctx.BroadcasterId,
            new(type, ReadDataObject(action, "request_data")),
            ctx.CancellationToken
        );
        if (response.IsFailure)
            return FailFrom(ctx, response, "OBS request failed");
        if (!response.Value.Ok)
        {
            ctx.Variables["obs.last_error"] = response.Value.Error ?? "OBS rejected the request";
            return ActionResult.Failure(response.Value.Error ?? "OBS rejected the request");
        }
        if (endsStream)
            await RaidHeldStreamStop.StoppedAsync(raids, mainChannel, ctx);
        ctx.Variables["obs.response"] = JsonSerializer.Serialize(
            response.Value.ResponseData ?? new Dictionary<string, object?>()
        );
        return ActionResult.Success($"'{type}' ok");
    }

    internal static Dictionary<string, object?>? ReadDataObject(ActionDefinition action, string key)
    {
        if (action.Parameters is null || !action.Parameters.TryGetValue(key, out JsonElement elem))
            return null;
        return elem.ValueKind == JsonValueKind.Object ? ReadObject(elem) : null;
    }

    // A nested object or array stays JSON, because OBS refuses a nested field sent as text ("must be an object").
    internal static Dictionary<string, object?> ReadObject(JsonElement elem)
    {
        Dictionary<string, object?> data = new();
        foreach (JsonProperty property in elem.EnumerateObject())
            data[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => property.Value.Clone(),
            };
        return data;
    }
}

/// <summary>Raw OBS-WS request batch. Config: <c>requests</c> (array), <c>execution?</c>, <c>halt_on_failure?</c>.</summary>
public sealed class ObsRequestBatchAction(
    IObsControlService obs,
    IOutgoingRaidStreamGate raids,
    MainChannelLookup mainChannel
) : ObsActionBase(obs)
{
    public override string ActionType => "obs_request_batch";

    public override LocalizedText Description => new("pipeline.obs_request_batch.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "requests",
                PipelineActionFieldKind.Text,
                Required: true,
                Repeatable: true,
                Templated: true,
                Description: new("pipeline.obs_request_batch.requests.help")
            ),
            new(
                "execution",
                PipelineActionFieldKind.Enum,
                Options: ["realtime", "frame", "parallel"],
                Description: new("pipeline.obs_request_batch.execution.help")
            ),
            new(
                "halt_on_failure",
                PipelineActionFieldKind.Boolean,
                Description: new("pipeline.obs_request_batch.halt_on_failure.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        Result<List<ObsRequest>> read = ReadRequests(action);
        if (read.IsFailure)
            return ActionResult.Failure(read.ErrorMessage ?? "obs_request_batch cannot be read");
        List<ObsRequest> requests = read.Value;

        bool endsStream = requests.Exists(request =>
            RaidHeldStreamStop.EndsStream(request.RequestType)
        );
        ActionResult? skipped = endsStream switch
        {
            true => await RaidHeldStreamStop.SkipAsync(raids, mainChannel, ctx),
            false => null,
        };
        if (skipped is { Succeeded: false })
            return skipped;
        if (skipped is not null)
        {
            // The rest of the batch runs now; only the stream stop waits for the raid.
            requests.RemoveAll(request => RaidHeldStreamStop.EndsStream(request.RequestType));
            endsStream = false;
            if (requests.Count == 0)
                return skipped;
        }

        string execution = Param(ctx, action, "execution")?.Trim().ToLowerInvariant() ?? "serial";
        ObsBatchExecution executionType = execution switch
        {
            "frame" => ObsBatchExecution.SerialFrame,
            "parallel" => ObsBatchExecution.Parallel,
            _ => ObsBatchExecution.SerialRealtime,
        };

        Result<IReadOnlyList<ObsResponse>> result = await Obs.RequestBatchAsync(
            ctx.BroadcasterId,
            new(requests, executionType, GetBool(action, "halt_on_failure")),
            ctx.CancellationToken
        );
        if (result.IsFailure)
            return FailFrom(ctx, result, "OBS batch failed");
        int failed = result.Value.Count(r => !r.Ok);
        if (endsStream && failed == 0)
            await RaidHeldStreamStop.StoppedAsync(raids, mainChannel, ctx);
        return (failed == 0) switch
        {
            true => ActionResult.Success(
                $"batch ok ({result.Value.Count} requests){HeldNote(skipped)}"
            ),
            false => ActionResult.Failure($"{failed}/{result.Value.Count} batch requests failed"),
        };
    }

    /// <summary>The requests of a batch step, in order; a failure says what the step misses.</summary>
    internal static Result<List<ObsRequest>> ReadRequests(ActionDefinition action)
    {
        if (
            action.Parameters is null
            || !action.Parameters.TryGetValue("requests", out JsonElement requestsEl)
            || requestsEl.ValueKind != JsonValueKind.Array
        )
            return Result.Failure<List<ObsRequest>>("obs_request_batch needs a 'requests' array");

        List<ObsRequest> requests = [];
        foreach (JsonElement item in requestsEl.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("request_type", out JsonElement typeEl)
                || typeEl.ValueKind != JsonValueKind.String
            )
                return Result.Failure<List<ObsRequest>>("each batch entry needs a 'request_type'");
            Dictionary<string, object?>? data = null;
            if (
                item.TryGetProperty("request_data", out JsonElement dataEl)
                && dataEl.ValueKind == JsonValueKind.Object
            )
                data = ObsRequestAction.ReadObject(dataEl);
            requests.Add(new(typeEl.GetString() ?? "", data));
        }
        return Result.Success(requests);
    }

    private static string HeldNote(ActionResult? skipped) =>
        skipped is { Output: { } note } ? $"; {note}" : string.Empty;
}

/// <summary>Vendor plugin call. Config: <c>vendor</c>, <c>request_type</c>, <c>request_data?</c>.</summary>
public sealed class ObsCallVendorAction(IObsControlService obs) : ObsActionBase(obs)
{
    public override string ActionType => "obs_call_vendor";

    public override LocalizedText Description => new("pipeline.obs_call_vendor.description");
    public override IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "vendor",
                PipelineActionFieldKind.Text,
                Required: true,
                Description: new("pipeline.obs_call_vendor.vendor.help")
            ),
            new(
                "request_type",
                PipelineActionFieldKind.Text,
                Required: true,
                Description: new("pipeline.obs_call_vendor.request_type.help")
            ),
            new(
                "request_data",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.obs_call_vendor.request_data.help")
            ),
        ];

    public override async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!TryRequire(ctx, action, "vendor", out string vendor, out ActionResult vendorFailure))
            return vendorFailure;
        if (!TryRequire(ctx, action, "request_type", out string type, out ActionResult typeFailure))
            return typeFailure;
        Result<ObsResponse> response = await Obs.CallVendorAsync(
            ctx.BroadcasterId,
            vendor,
            type,
            ObsRequestAction.ReadDataObject(action, "request_data"),
            ctx.CancellationToken
        );
        if (response.IsFailure)
            return FailFrom(ctx, response, "vendor call failed");
        return response.Value.Ok switch
        {
            true => ActionResult.Success($"vendor '{vendor}' '{type}' ok"),
            false => ActionResult.Failure(response.Value.Error ?? "vendor call rejected"),
        };
    }
}
