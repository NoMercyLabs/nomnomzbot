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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// Typed OBS ops (obs-control.md §3.1/D7) — each builds the exact OBS-WS request and rides
/// <see cref="IObsTransport"/> with a fresh command id. The D7 nuances live here: source visibility
/// resolves the numeric scene-item id first; volume takes dB XOR multiplier; media verbs map to the
/// <c>OBS_WEBSOCKET_MEDIA_INPUT_ACTION_*</c> constants; the browser refresh presses the input's
/// <c>refreshnocache</c> button.
/// </summary>
public class ObsControlService : IObsControlService
{
    private readonly IObsTransport _transport;

    public ObsControlService(IObsTransport transport)
    {
        _transport = transport;
    }

    // ── Scenes / items ──────────────────────────────────────────────────────

    public Task<Result> SwitchSceneAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetCurrentProgramScene",
            new() { ["sceneName"] = sceneName },
            ct
        );

    public Task<Result> SetPreviewSceneAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetCurrentPreviewScene",
            new() { ["sceneName"] = sceneName },
            ct
        );

    public async Task<Result> SetSourceVisibleAsync(
        Guid broadcasterId,
        string sceneName,
        string sourceName,
        bool visible,
        CancellationToken ct = default
    )
    {
        // D7: SetSceneItemEnabled wants the NUMERIC item id — resolve it from the source name first.
        Result<ObsResponse> item = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(
                "GetSceneItemId",
                new Dictionary<string, object?>
                {
                    ["sceneName"] = sceneName,
                    ["sourceName"] = sourceName,
                }
            ),
            ct
        );
        Result itemStatus = ToStatus(item);
        if (itemStatus.IsFailure)
            return itemStatus;
        if (
            item.Value.ResponseData is null
            || !item.Value.ResponseData.TryGetValue("sceneItemId", out object? idValue)
            || idValue is null
        )
            return Result.Failure(
                $"Source '{sourceName}' was not found in scene '{sceneName}'.",
                "NOT_FOUND"
            );

        return await SendStatusAsync(
            broadcasterId,
            ObsWriteRequests.SceneItemEnabled(sceneName, (int)Convert.ToDouble(idValue), visible),
            ct
        );
    }

    public Task<Result> SetSceneItemEnabledAsync(
        Guid broadcasterId,
        string sceneName,
        int sceneItemId,
        bool enabled,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            ObsWriteRequests.SceneItemEnabled(sceneName, sceneItemId, enabled),
            ct
        );

    public Task<Result> SetSceneItemLockedAsync(
        Guid broadcasterId,
        string sceneName,
        int sceneItemId,
        bool locked,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            ObsWriteRequests.SceneItemLocked(sceneName, sceneItemId, locked),
            ct
        );

    // ── Audio / inputs ──────────────────────────────────────────────────────

    public Task<Result> SetInputMuteAsync(
        Guid broadcasterId,
        string inputName,
        bool muted,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetInputMute",
            new() { ["inputName"] = inputName, ["inputMuted"] = muted },
            ct
        );

    public Task<Result> ToggleInputMuteAsync(
        Guid broadcasterId,
        string inputName,
        CancellationToken ct = default
    ) => SendStatusAsync(broadcasterId, "ToggleInputMute", new() { ["inputName"] = inputName }, ct);

    public Task<Result> SetInputVolumeAsync(
        Guid broadcasterId,
        string inputName,
        double? volumeDb,
        double? volumeMul,
        CancellationToken ct = default
    )
    {
        // D7: exactly one of dB / multiplier.
        if (volumeDb is null == volumeMul is null)
            return Task.FromResult(
                Errors.ValidationFailed("Provide exactly one of volume_db or volume_mul.")
            );
        Dictionary<string, object?> data = new() { ["inputName"] = inputName };
        if (volumeDb is { } db)
            data["inputVolumeDb"] = db;
        else
            data["inputVolumeMul"] = volumeMul;
        return SendStatusAsync(broadcasterId, "SetInputVolume", data, ct);
    }

    // ── Filters ─────────────────────────────────────────────────────────────

    public Task<Result> SetFilterEnabledAsync(
        Guid broadcasterId,
        string sourceName,
        string filterName,
        bool enabled,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            ObsWriteRequests.SourceFilterEnabled(sourceName, filterName, enabled),
            ct
        );

    // ── Outputs ─────────────────────────────────────────────────────────────

    public Task<Result> SetRecordingAsync(
        Guid broadcasterId,
        RecordAction action,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            action switch
            {
                RecordAction.Start => "StartRecord",
                RecordAction.Stop => "StopRecord",
                RecordAction.Toggle => "ToggleRecord",
                RecordAction.Pause => "PauseRecord",
                RecordAction.Resume => "ResumeRecord",
                RecordAction.Split => "SplitRecordFile",
                _ => "ToggleRecord",
            },
            null,
            ct
        );

    public Task<Result> SetStreamingAsync(
        Guid broadcasterId,
        ObsToggle action,
        CancellationToken ct = default
    ) => SendStatusAsync(broadcasterId, ToggleRequest(action, "Stream"), null, ct);

    public Task<Result> SetReplayBufferAsync(
        Guid broadcasterId,
        ObsToggle action,
        CancellationToken ct = default
    ) => SendStatusAsync(broadcasterId, ToggleRequest(action, "ReplayBuffer"), null, ct);

    public Task<Result> SaveReplayBufferAsync(Guid broadcasterId, CancellationToken ct = default) =>
        SendStatusAsync(broadcasterId, "SaveReplayBuffer", null, ct);

    public Task<Result> SetVirtualCamAsync(
        Guid broadcasterId,
        ObsToggle action,
        CancellationToken ct = default
    ) => SendStatusAsync(broadcasterId, ToggleRequest(action, "VirtualCam"), null, ct);

    private static string ToggleRequest(ObsToggle action, string output) =>
        action switch
        {
            ObsToggle.Start => $"Start{output}",
            ObsToggle.Stop => $"Stop{output}",
            _ => $"Toggle{output}",
        };

    // ── Transitions / media / hotkeys ───────────────────────────────────────

    public Task<Result> SetCurrentTransitionAsync(
        Guid broadcasterId,
        string transitionName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetCurrentSceneTransition",
            new() { ["transitionName"] = transitionName },
            ct
        );

    public async Task<Result> TriggerStudioTransitionAsync(
        Guid broadcasterId,
        int? durationMs,
        CancellationToken ct = default
    )
    {
        if (durationMs is { } duration)
        {
            Result setDuration = await SendStatusAsync(
                broadcasterId,
                "SetCurrentSceneTransitionDuration",
                new() { ["transitionDuration"] = duration },
                ct
            );
            if (setDuration.IsFailure)
                return setDuration;
        }
        return await SendStatusAsync(broadcasterId, "TriggerStudioModeTransition", null, ct);
    }

    public Task<Result> SetStudioModeEnabledAsync(
        Guid broadcasterId,
        bool enabled,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetStudioModeEnabled",
            new() { ["studioModeEnabled"] = enabled },
            ct
        );

    public Task<Result> TriggerMediaAsync(
        Guid broadcasterId,
        string inputName,
        MediaAction action,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "TriggerMediaInputAction",
            new()
            {
                ["inputName"] = inputName,
                ["mediaAction"] = action switch
                {
                    MediaAction.Play => "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_PLAY",
                    MediaAction.Pause => "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_PAUSE",
                    MediaAction.Stop => "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_STOP",
                    MediaAction.Restart => "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_RESTART",
                    MediaAction.Next => "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_NEXT",
                    _ => "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_PREVIOUS",
                },
            },
            ct
        );

    public Task<Result> TriggerHotkeyAsync(
        Guid broadcasterId,
        string hotkeyName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "TriggerHotkeyByName",
            new() { ["hotkeyName"] = hotkeyName },
            ct
        );

    public async Task<Result<IReadOnlyList<string>>> GetHotkeyListAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetHotkeyList", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<string>>(status.ErrorMessage!, status.ErrorCode!);

        List<string> hotkeys = [];
        if (response.Value.ResponseData?.GetValueOrDefault("hotkeys") is string hotkeysJson)
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(
                hotkeysJson
            );
            foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
            {
                string? name = item.GetString();
                if (!string.IsNullOrEmpty(name))
                    hotkeys.Add(name);
            }
        }
        return Result.Success<IReadOnlyList<string>>(hotkeys);
    }

    public Task<Result> RefreshBrowserAsync(
        Guid broadcasterId,
        string inputName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "PressInputPropertiesButton",
            new() { ["inputName"] = inputName, ["propertyName"] = "refreshnocache" },
            ct
        );

    public async Task<Result<string>> ScreenshotAsync(
        Guid broadcasterId,
        ObsScreenshotRequest request,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            ObsWriteRequests.SourceScreenshot(request),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<string>(status.ErrorMessage!, status.ErrorCode!);
        string? image = response.Value.ResponseData?.GetValueOrDefault("imageData") as string;
        return (image is null) switch
        {
            true => Result.Failure<string>("OBS returned no image data.", "OBS_ERROR"),
            false => Result.Success(image),
        };
    }

    // ── Generic pass-through ────────────────────────────────────────────────

    public async Task<Result<ObsResponse>> RequestAsync(
        Guid broadcasterId,
        ObsRequest request,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            request,
            ct
        );
        return response.IsSuccess switch
        {
            true => Result.Success(ObsSecretRedactor.Redact(response.Value)),
            false => response,
        };
    }

    public async Task<Result<IReadOnlyList<ObsResponse>>> RequestBatchAsync(
        Guid broadcasterId,
        ObsRequestBatch batch,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<ObsResponse>> responses = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            batch,
            ct
        );
        return responses.IsSuccess switch
        {
            true => Result.Success(ObsSecretRedactor.Redact(responses.Value)),
            false => responses,
        };
    }

    public Task<Result<ObsResponse>> CallVendorAsync(
        Guid broadcasterId,
        string vendorName,
        string requestType,
        IReadOnlyDictionary<string, object?>? data,
        CancellationToken ct = default
    ) =>
        _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(
                "CallVendorRequest",
                new Dictionary<string, object?>
                {
                    ["vendorName"] = vendorName,
                    ["requestType"] = requestType,
                    ["requestData"] = data,
                }
            ),
            ct
        );

    // ── State ───────────────────────────────────────────────────────────────

    public async Task<Result<ObsStateDto>> GetStateAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<ObsResponse>> batch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new([
                new("GetCurrentProgramScene", null),
                new("GetStreamStatus", null),
                new("GetRecordStatus", null),
                new("GetReplayBufferStatus", null),
            ]),
            ct
        );
        if (batch.IsFailure)
            return Result.Failure<ObsStateDto>(batch.ErrorMessage!, batch.ErrorCode!);

        IReadOnlyList<ObsResponse> results = batch.Value;
        // A stream/record read that failed or never came back is unknown, never "off air".
        if (results.ElementAtOrDefault(1)?.Ok != true || results.ElementAtOrDefault(2)?.Ok != true)
            return Result.Failure<ObsStateDto>(
                "OBS did not report its stream and record status.",
                "OBS_STATE_UNREADABLE"
            );

        string? scene =
            results
                .ElementAtOrDefault(0)
                ?.ResponseData?.GetValueOrDefault("currentProgramSceneName") as string;
        bool streaming = GetBool(results.ElementAtOrDefault(1), "outputActive");
        bool recording = GetBool(results.ElementAtOrDefault(2), "outputActive");
        bool recordPaused = GetBool(results.ElementAtOrDefault(2), "outputPaused");
        string? timecode =
            results.ElementAtOrDefault(2)?.ResponseData?.GetValueOrDefault("outputTimecode")
            as string;
        string? streamTimecode =
            results.ElementAtOrDefault(1)?.ResponseData?.GetValueOrDefault("outputTimecode")
            as string;
        // GetReplayBufferStatus fails when the buffer output doesn't exist — that reads as inactive.
        bool replayActive = GetBool(results.ElementAtOrDefault(3), "outputActive");

        return Result.Success(
            new ObsStateDto(
                scene,
                streaming,
                recording,
                recordPaused,
                replayActive,
                timecode,
                streamTimecode
            )
        );
    }

    public async Task<Result<IReadOnlyList<ObsSceneDto>>> GetScenesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetSceneList", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsSceneDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        string? current =
            response.Value.ResponseData?.GetValueOrDefault("currentProgramSceneName") as string;
        List<ObsSceneDto> scenes = [];
        if (response.Value.ResponseData?.GetValueOrDefault("scenes") is string scenesJson)
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(
                scenesJson
            );
            foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
                if (item.TryGetProperty("sceneName", out System.Text.Json.JsonElement nameEl))
                {
                    string name = nameEl.GetString() ?? "";
                    scenes.Add(new(name, name == current));
                }
        }
        return Result.Success<IReadOnlyList<ObsSceneDto>>(scenes);
    }

    public async Task<Result<IReadOnlyList<ObsInputKindDto>>> GetInputKindsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            ObsWriteRequests.InputKindList(),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsInputKindDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        List<string> kinds = response.Value.ResponseData?.GetValueOrDefault("inputKinds") switch
        {
            string kindsJson => ObsSceneLayoutParser.ParseNames(kindsJson),
            _ => [],
        };
        if (kinds.Count == 0)
            return Result.Success<IReadOnlyList<ObsInputKindDto>>([]);

        return await ReadDefaultSettingsAsync(broadcasterId, kinds, ct);
    }

    // One batch that does not halt: a kind OBS cannot describe keeps its place with no default settings.
    private async Task<Result<IReadOnlyList<ObsInputKindDto>>> ReadDefaultSettingsAsync(
        Guid broadcasterId,
        List<string> kinds,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<ObsResponse>> batch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new([.. kinds.Select(ObsWriteRequests.InputDefaultSettings)], HaltOnFailure: false),
            ct
        );
        if (batch.IsFailure)
            return Result.Failure<IReadOnlyList<ObsInputKindDto>>(
                batch.ErrorMessage!,
                batch.ErrorCode!
            );

        return Result.Success<IReadOnlyList<ObsInputKindDto>>([
            .. kinds.Select(
                (kind, i) =>
                    new ObsInputKindDto(kind, DefaultSettingsOf(batch.Value.ElementAtOrDefault(i)))
            ),
        ]);
    }

    private static System.Text.Json.JsonElement? DefaultSettingsOf(ObsResponse? response) =>
        response switch
        {
            { Ok: true }
                when response.ResponseData?.GetValueOrDefault("defaultInputSettings")
                    is string settingsJson => ObsSceneLayoutParser.ParseSettings(settingsJson),
            _ => null,
        };

    public async Task<Result<IReadOnlyList<ObsInputDto>>> GetInputsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetInputList", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsInputDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        List<(string Name, string Kind)> raw = [];
        if (response.Value.ResponseData?.GetValueOrDefault("inputs") is string inputsJson)
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(
                inputsJson
            );
            foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
            {
                string name = item.TryGetProperty(
                    "inputName",
                    out System.Text.Json.JsonElement nameEl
                ) switch
                {
                    true => nameEl.GetString() ?? "",
                    false => "",
                };
                string kind = item.TryGetProperty(
                    "inputKind",
                    out System.Text.Json.JsonElement kindEl
                ) switch
                {
                    true => kindEl.GetString() ?? "",
                    false => "",
                };
                raw.Add((name, kind));
            }
        }

        if (raw.Count == 0)
            return Result.Success<IReadOnlyList<ObsInputDto>>([]);

        // Enrich each input with its live mute + volume so the dashboard mixer opens on real levels — one batch of
        // GetInputMute/GetInputVolume per input, HaltOnFailure off so a non-audio input (browser/image) that
        // rejects these simply leaves mute/volume null (that is how the mixer tells audio inputs apart).
        List<ObsRequest> probes = [];
        foreach ((string Name, string Kind) input in raw)
        {
            probes.Add(
                new("GetInputMute", new Dictionary<string, object?> { ["inputName"] = input.Name })
            );
            probes.Add(
                new(
                    "GetInputVolume",
                    new Dictionary<string, object?> { ["inputName"] = input.Name }
                )
            );
        }

        Result<IReadOnlyList<ObsResponse>> probeBatch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(probes, HaltOnFailure: false),
            ct
        );
        IReadOnlyList<ObsResponse>? probeResults = probeBatch.IsSuccess ? probeBatch.Value : null;

        List<ObsInputDto> inputs = [];
        for (int i = 0; i < raw.Count; i++)
        {
            bool? muted = null;
            double? volumeDb = null;
            if (probeResults is not null && probeResults.Count > (2 * i) + 1)
            {
                ObsResponse muteResp = probeResults[2 * i];
                if (muteResp.Ok && muteResp.ResponseData?.GetValueOrDefault("inputMuted") is bool m)
                    muted = m;

                ObsResponse volResp = probeResults[(2 * i) + 1];
                if (
                    volResp.Ok
                    && volResp.ResponseData?.GetValueOrDefault("inputVolumeDb") is double db
                )
                    volumeDb = db;
            }
            inputs.Add(new(raw[i].Name, raw[i].Kind, muted, volumeDb));
        }
        return Result.Success<IReadOnlyList<ObsInputDto>>(inputs);
    }

    public async Task<Result<IReadOnlyList<ObsBrowserSourceDto>>> GetBrowserSourcesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(
                "GetInputList",
                new Dictionary<string, object?> { ["inputKind"] = "browser_source" }
            ),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsBrowserSourceDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        List<string> names = [];
        if (response.Value.ResponseData?.GetValueOrDefault("inputs") is string inputsJson)
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(
                inputsJson
            );
            foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
                if (
                    item.TryGetProperty("inputName", out System.Text.Json.JsonElement nameEl)
                    && nameEl.GetString() is { Length: > 0 } name
                )
                    names.Add(name);
        }

        if (names.Count == 0)
            return Result.Success<IReadOnlyList<ObsBrowserSourceDto>>([]);

        // One settings read (the address, the shut-down-while-hidden flag) and one "is it showing" read per source.
        // HaltOnFailure off, so one source OBS cannot answer for is skipped instead of hiding the rest.
        List<ObsRequest> probes = [];
        foreach (string name in names)
        {
            probes.Add(
                new("GetInputSettings", new Dictionary<string, object?> { ["inputName"] = name })
            );
            probes.Add(
                new("GetSourceActive", new Dictionary<string, object?> { ["sourceName"] = name })
            );
        }

        Result<IReadOnlyList<ObsResponse>> batch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(probes, HaltOnFailure: false),
            ct
        );
        if (batch.IsFailure)
            return Result.Failure<IReadOnlyList<ObsBrowserSourceDto>>(
                batch.ErrorMessage!,
                batch.ErrorCode!
            );

        // A failed scene read fails the whole read: without it the bot cannot tell a hidden source from a shown one.
        Result<HashSet<string>> enabledNames = await ReadEnabledSceneSourceNamesAsync(
            broadcasterId,
            ct
        );
        if (enabledNames.IsFailure)
            return Result.Failure<IReadOnlyList<ObsBrowserSourceDto>>(
                enabledNames.ErrorMessage!,
                enabledNames.ErrorCode!
            );

        List<ObsBrowserSourceDto> sources = [];
        for (int i = 0; i < names.Count; i++)
        {
            ObsResponse? settings = batch.Value.ElementAtOrDefault(2 * i);
            ObsResponse? active = batch.Value.ElementAtOrDefault((2 * i) + 1);
            if (settings?.Ok != true)
                continue;

            string? settingsJson =
                settings.ResponseData?.GetValueOrDefault("inputSettings") as string;
            if (!TryReadBrowserSettings(settingsJson, out string url, out bool shutdownWhenHidden))
                continue;

            bool showing = GetBool(active, "videoActive");
            sources.Add(
                new(
                    names[i],
                    url,
                    !shutdownWhenHidden || showing,
                    enabledNames.Value.Contains(names[i])
                )
            );
        }
        return Result.Success<IReadOnlyList<ObsBrowserSourceDto>>(sources);
    }

    // The names of the sources that sit, switched on, in at least one scene. A source inside a group is not listed
    // by GetSceneItemList, so it counts as not shown: the safe side, the bot then leaves it alone.
    private async Task<Result<HashSet<string>>> ReadEnabledSceneSourceNamesAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<ObsSceneDto>> scenes = await GetScenesAsync(broadcasterId, ct);
        if (scenes.IsFailure)
            return Result.Failure<HashSet<string>>(scenes.ErrorMessage!, scenes.ErrorCode!);

        HashSet<string> enabled = [];
        foreach (ObsSceneDto scene in scenes.Value)
        {
            Result<IReadOnlyList<ObsSceneItemDto>> items = await GetSceneItemListAsync(
                broadcasterId,
                scene.Name,
                ct
            );
            if (items.IsFailure)
                return Result.Failure<HashSet<string>>(items.ErrorMessage!, items.ErrorCode!);

            foreach (ObsSceneItemDto item in items.Value)
                if (item.Enabled)
                    enabled.Add(item.SourceName);
        }
        return Result.Success(enabled);
    }

    // A browser source's settings hold its address under "url" (a local file source holds none) and whether OBS
    // unloads the page while it is hidden under "shutdown". A source with no address is not a page the bot can match.
    private static bool TryReadBrowserSettings(
        string? settingsJson,
        out string url,
        out bool shutdownWhenHidden
    )
    {
        url = "";
        shutdownWhenHidden = false;
        if (string.IsNullOrWhiteSpace(settingsJson))
            return false;

        using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(settingsJson);
        System.Text.Json.JsonElement root = doc.RootElement;
        if (
            root.ValueKind != System.Text.Json.JsonValueKind.Object
            || !root.TryGetProperty("url", out System.Text.Json.JsonElement urlEl)
            || urlEl.ValueKind != System.Text.Json.JsonValueKind.String
            || string.IsNullOrWhiteSpace(urlEl.GetString())
        )
            return false;

        url = urlEl.GetString()!;
        shutdownWhenHidden =
            root.TryGetProperty("shutdown", out System.Text.Json.JsonElement shutdownEl)
            && shutdownEl.ValueKind == System.Text.Json.JsonValueKind.True;
        return true;
    }

    public async Task<Result<IReadOnlyList<ObsSceneItemDto>>> GetSceneItemListAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetSceneItemList", new Dictionary<string, object?> { ["sceneName"] = sceneName }),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsSceneItemDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        return Result.Success<IReadOnlyList<ObsSceneItemDto>>([
            .. LayoutItemsOf(response.Value)
                .Select(item => new ObsSceneItemDto(
                    item.SceneItemId,
                    item.SourceName,
                    item.Enabled,
                    item.Locked
                )),
        ]);
    }

    public async Task<Result<ObsLayoutSceneDto>> GetSceneItemTreeAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    )
    {
        Result<List<ObsLayoutItemDto>> items = await ReadItemsAsync(
            broadcasterId,
            "GetSceneItemList",
            sceneName,
            ct
        );
        if (items.IsFailure)
            return Result.Failure<ObsLayoutSceneDto>(items.ErrorMessage!, items.ErrorCode!);

        Dictionary<string, List<ObsLayoutItemDto>> children = [];
        foreach (
            string group in items.Value.Where(i => i.IsGroup).Select(i => i.SourceName).Distinct()
        )
        {
            Result<List<ObsLayoutItemDto>> inGroup = await ReadItemsAsync(
                broadcasterId,
                "GetGroupSceneItemList",
                group,
                ct
            );
            if (inGroup.IsFailure)
                return Result.Failure<ObsLayoutSceneDto>(inGroup.ErrorMessage!, inGroup.ErrorCode!);
            children[group] = inGroup.Value;
        }

        return Result.Success(
            new ObsLayoutSceneDto(
                sceneName,
                [.. items.Value.Select(i => WithChildren(i, children))]
            )
        );
    }

    private async Task<Result<List<ObsLayoutItemDto>>> ReadItemsAsync(
        Guid broadcasterId,
        string requestType,
        string sceneName,
        CancellationToken ct
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(requestType, new Dictionary<string, object?> { ["sceneName"] = sceneName }),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<List<ObsLayoutItemDto>>(status.ErrorMessage!, status.ErrorCode!);

        return Result.Success(LayoutItemsOf(response.Value));
    }

    // GetSceneItemList and GetGroupSceneItemList answer the same "sceneItems" shape.
    private static List<ObsLayoutItemDto> LayoutItemsOf(ObsResponse response) =>
        response.ResponseData?.GetValueOrDefault("sceneItems") switch
        {
            string itemsJson => ObsSceneLayoutParser.ParseItems(itemsJson),
            _ => [],
        };

    public async Task<Result<ObsSceneLayoutDto>> GetSceneLayoutAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<ObsSceneDto>> scenes = await GetScenesAsync(broadcasterId, ct);
        if (scenes.IsFailure)
            return Result.Failure<ObsSceneLayoutDto>(scenes.ErrorMessage!, scenes.ErrorCode!);

        ObsCanvas? canvas = await ObsCanvas.ReadAsync(this, broadcasterId, ct);
        if (canvas is null)
            return Result.Failure<ObsSceneLayoutDto>(
                "OBS did not report its canvas size.",
                "OBS_ERROR"
            );

        // Every read below is one batch, so the whole layout costs a fixed number of round trips, however many
        // scenes, groups and sources OBS holds.
        List<string> sceneNames = [.. scenes.Value.Select(scene => scene.Name)];
        Result<List<List<ObsLayoutItemDto>>> sceneItems = await ReadLayoutItemListsAsync(
            broadcasterId,
            "GetSceneItemList",
            sceneNames,
            ct
        );
        if (sceneItems.IsFailure)
            return Result.Failure<ObsSceneLayoutDto>(
                sceneItems.ErrorMessage!,
                sceneItems.ErrorCode!
            );

        List<string> groupNames =
        [
            .. sceneItems
                .Value.SelectMany(items => items)
                .Where(item => item.IsGroup)
                .Select(item => item.SourceName)
                .Distinct(),
        ];
        Result<List<List<ObsLayoutItemDto>>> groupItems = await ReadLayoutItemListsAsync(
            broadcasterId,
            "GetGroupSceneItemList",
            groupNames,
            ct
        );
        if (groupItems.IsFailure)
            return Result.Failure<ObsSceneLayoutDto>(
                groupItems.ErrorMessage!,
                groupItems.ErrorCode!
            );

        Dictionary<string, List<ObsLayoutItemDto>> children = groupNames
            .Zip(groupItems.Value)
            .ToDictionary(pair => pair.First, pair => pair.Second);
        List<ObsLayoutSceneDto> layoutScenes =
        [
            .. sceneNames.Select(
                (name, i) =>
                    new ObsLayoutSceneDto(
                        name,
                        [.. sceneItems.Value[i].Select(item => WithChildren(item, children))]
                    )
            ),
        ];

        LayoutSourceDetails details = await ReadSourceDetailsAsync(broadcasterId, layoutScenes, ct);

        return Result.Success(
            new ObsSceneLayoutDto(
                new(canvas.Width, canvas.Height),
                scenes.Value.FirstOrDefault(s => s.IsCurrent)?.Name,
                [.. layoutScenes.Select(scene => WithDetails(scene, details))]
            )
        );
    }

    private static ObsLayoutItemDto WithChildren(
        ObsLayoutItemDto item,
        Dictionary<string, List<ObsLayoutItemDto>> children
    ) =>
        item.IsGroup switch
        {
            true => item with { Children = children.GetValueOrDefault(item.SourceName) ?? [] },
            false => item,
        };

    // What the layout adds per source beyond the item lists: the bot widget a browser source shows, a color
    // source's color, and the source's filters.
    private sealed record LayoutSourceDetails(
        Dictionary<string, Guid> WidgetIds,
        Dictionary<string, string> Colors,
        Dictionary<string, List<ObsFilterDto>> Filters
    );

    private static HashSet<string> SourceNames(IEnumerable<ObsLayoutSceneDto> scenes) =>
        [
            .. scenes.Select(scene => scene.Name),
            .. scenes
                .SelectMany(scene => scene.Items)
                .SelectMany(item => item.Children?.Prepend(item) ?? [item])
                .Select(item => item.SourceName),
        ];

    private static readonly string[] BrowserInputKinds = ["browser_source"];
    private static readonly string[] ColorInputKinds = ["color_source_v3", "color_source"];

    private static HashSet<string> SourceNamesOfKinds(
        IEnumerable<ObsLayoutSceneDto> scenes,
        string[] inputKinds
    ) =>
        [
            .. scenes
                .SelectMany(scene => scene.Items)
                .SelectMany(item => item.Children?.Prepend(item) ?? [item])
                .Where(item => item.InputKind is not null && inputKinds.Contains(item.InputKind))
                .Select(item => item.SourceName),
        ];

    // One settings probe per browser source and per color source, and one filter read per source, in one batch that
    // does not halt: a source OBS cannot answer for shows no widget, no color and no filters. The address itself
    // never leaves this method.
    private async Task<LayoutSourceDetails> ReadSourceDetailsAsync(
        Guid broadcasterId,
        List<ObsLayoutSceneDto> scenes,
        CancellationToken ct
    )
    {
        List<string> browserNames = [.. SourceNamesOfKinds(scenes, BrowserInputKinds)];
        List<string> colorNames = [.. SourceNamesOfKinds(scenes, ColorInputKinds)];
        List<string> sourceNames = [.. SourceNames(scenes)];
        List<ObsRequest> probes =
        [
            .. browserNames
                .Concat(colorNames)
                .Select(name => new ObsRequest(
                    "GetInputSettings",
                    new Dictionary<string, object?> { ["inputName"] = name }
                )),
            .. sourceNames.Select(name => new ObsRequest(
                "GetSourceFilterList",
                new Dictionary<string, object?> { ["sourceName"] = name }
            )),
        ];
        LayoutSourceDetails details = new([], [], []);
        if (probes.Count == 0)
            return details;

        Result<IReadOnlyList<ObsResponse>> batch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(probes, HaltOnFailure: false),
            ct
        );
        if (batch.IsFailure)
            return details;

        for (int i = 0; i < browserNames.Count; i++)
            if (TryReadWidgetId(batch.Value.ElementAtOrDefault(i), out Guid widgetId))
                details.WidgetIds[browserNames[i]] = widgetId;

        for (int i = 0; i < colorNames.Count; i++)
            if (
                batch.Value.ElementAtOrDefault(browserNames.Count + i) is { Ok: true } settings
                && settings.ResponseData?.GetValueOrDefault("inputSettings") is string settingsJson
                && ObsSceneLayoutParser.ParseCssColor(settingsJson) is { } color
            )
                details.Colors[colorNames[i]] = color;

        int filterStart = browserNames.Count + colorNames.Count;
        for (int i = 0; i < sourceNames.Count; i++)
            if (batch.Value.ElementAtOrDefault(filterStart + i) is { Ok: true } filters)
                details.Filters[sourceNames[i]] = FiltersOf(filters);

        return details;
    }

    private static bool TryReadWidgetId(ObsResponse? settings, out Guid widgetId)
    {
        widgetId = Guid.Empty;
        return settings is { Ok: true }
            && TryReadBrowserSettings(
                settings.ResponseData?.GetValueOrDefault("inputSettings") as string,
                out string url,
                out bool _
            )
            && Recovery.ObsWidgetSourceAddress.TryGetWidgetId(url, out widgetId);
    }

    private static ObsLayoutSceneDto WithDetails(
        ObsLayoutSceneDto scene,
        LayoutSourceDetails details
    ) =>
        scene with
        {
            Items = [.. scene.Items.Select(item => WithDetails(item, details))],
            Filters = details.Filters.GetValueOrDefault(scene.Name) ?? [],
        };

    private static ObsLayoutItemDto WithDetails(
        ObsLayoutItemDto item,
        LayoutSourceDetails details
    ) =>
        item with
        {
            WidgetId = details.WidgetIds.TryGetValue(item.SourceName, out Guid widgetId) switch
            {
                true => widgetId,
                false => null,
            },
            Color = details.Colors.GetValueOrDefault(item.SourceName),
            Filters = details.Filters.GetValueOrDefault(item.SourceName) ?? [],
            Children = item.Children switch
            {
                null => null,
                IReadOnlyList<ObsLayoutItemDto> children =>
                [
                    .. children.Select(child => WithDetails(child, details)),
                ],
            },
        };

    // One item-list read per scene (or group), as one batch. Any scene OBS cannot list fails the whole read: a
    // layout with a scene missing its items would draw that scene empty.
    private async Task<Result<List<List<ObsLayoutItemDto>>>> ReadLayoutItemListsAsync(
        Guid broadcasterId,
        string requestType,
        List<string> sceneNames,
        CancellationToken ct
    )
    {
        if (sceneNames.Count == 0)
            return Result.Success<List<List<ObsLayoutItemDto>>>([]);

        Result<IReadOnlyList<ObsResponse>> batch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(
                [
                    .. sceneNames.Select(name => new ObsRequest(
                        requestType,
                        new Dictionary<string, object?> { ["sceneName"] = name }
                    )),
                ],
                HaltOnFailure: false
            ),
            ct
        );
        if (batch.IsFailure)
            return Result.Failure<List<List<ObsLayoutItemDto>>>(
                batch.ErrorMessage!,
                batch.ErrorCode!
            );

        List<List<ObsLayoutItemDto>> lists = [];
        for (int i = 0; i < sceneNames.Count; i++)
        {
            Result status = ToStatus(
                batch.Value.ElementAtOrDefault(i) switch
                {
                    null => Result.Failure<ObsResponse>(
                        $"OBS did not answer for \"{sceneNames[i]}\".",
                        "OBS_ERROR"
                    ),
                    ObsResponse response => Result.Success(response),
                }
            );
            if (status.IsFailure)
                return Result.Failure<List<List<ObsLayoutItemDto>>>(
                    status.ErrorMessage!,
                    status.ErrorCode!
                );

            lists.Add(LayoutItemsOf(batch.Value[i]));
        }
        return Result.Success(lists);
    }

    public async Task<Result<ObsVirtualCamStatusDto>> GetVirtualCamStatusAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetVirtualCamStatus", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<ObsVirtualCamStatusDto>(status.ErrorMessage!, status.ErrorCode!);

        return Result.Success(new ObsVirtualCamStatusDto(GetBool(response.Value, "outputActive")));
    }

    public async Task<Result<ObsStatsDto>> GetStatsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<ObsResponse>> batch = await _transport.SendBatchAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new([
                new("GetStats", null),
                new("GetStreamStatus", null),
                new("GetRecordStatus", null),
                new("GetVideoSettings", null),
            ]),
            ct
        );
        if (batch.IsFailure)
            return Result.Failure<ObsStatsDto>(batch.ErrorMessage!, batch.ErrorCode!);

        ObsResponse? stats = batch.Value.ElementAtOrDefault(0);
        if (stats?.Ok != true)
            return Result.Failure<ObsStatsDto>(
                stats?.Error ?? "OBS rejected the request.",
                "OBS_ERROR"
            );

        // The status reads are best-effort: a missing answer reads as inactive, zero, never a failure.
        IReadOnlyDictionary<string, object?>? data = stats.ResponseData;
        IReadOnlyDictionary<string, object?>? stream = batch
            .Value.ElementAtOrDefault(1)
            ?.ResponseData;
        IReadOnlyDictionary<string, object?>? record = batch
            .Value.ElementAtOrDefault(2)
            ?.ResponseData;
        IReadOnlyDictionary<string, object?>? video = batch
            .Value.ElementAtOrDefault(3)
            ?.ResponseData;
        double fpsDenominator = GetDouble(video, "fpsDenominator");

        return Result.Success(
            new ObsStatsDto(
                GetDouble(data, "cpuUsage"),
                GetDouble(data, "memoryUsage"),
                GetDouble(data, "activeFps"),
                GetInt(data, "renderTotalFrames"),
                GetInt(data, "renderSkippedFrames"),
                GetInt(data, "outputTotalFrames"),
                GetInt(data, "outputSkippedFrames"),
                GetBool(stream, "outputActive"),
                GetBool(stream, "outputReconnecting"),
                GetDouble(stream, "outputCongestion"),
                GetLong(stream, "outputBytes"),
                GetInt(stream, "outputTotalFrames"),
                GetInt(stream, "outputSkippedFrames"),
                GetString(stream, "outputTimecode"),
                GetBool(record, "outputActive"),
                GetBool(record, "outputPaused"),
                GetLong(record, "outputBytes"),
                GetString(record, "outputTimecode"),
                fpsDenominator > 0 ? GetDouble(video, "fpsNumerator") / fpsDenominator : 0
            )
        );
    }

    public async Task<Result<IReadOnlyList<ObsTransitionDto>>> GetSceneTransitionListAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetSceneTransitionList", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsTransitionDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        string? current =
            response.Value.ResponseData?.GetValueOrDefault("currentSceneTransitionName") as string;
        List<ObsTransitionDto> transitions = [];
        if (response.Value.ResponseData?.GetValueOrDefault("transitions") is string transitionsJson)
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(
                transitionsJson
            );
            foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
                if (item.TryGetProperty("transitionName", out System.Text.Json.JsonElement nameEl))
                {
                    string name = nameEl.GetString() ?? "";
                    transitions.Add(new(name, name == current));
                }
        }
        return Result.Success<IReadOnlyList<ObsTransitionDto>>(transitions);
    }

    public async Task<Result<IReadOnlyList<ObsSceneCollectionDto>>> GetSceneCollectionsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<(string? Current, List<string> Names)> list = await GetNameListAsync(
            broadcasterId,
            "GetSceneCollectionList",
            "currentSceneCollectionName",
            "sceneCollections",
            ct
        );
        if (list.IsFailure)
            return Result.Failure<IReadOnlyList<ObsSceneCollectionDto>>(
                list.ErrorMessage!,
                list.ErrorCode!
            );

        return Result.Success<IReadOnlyList<ObsSceneCollectionDto>>(
            list.Value.Names.ConvertAll(name => new ObsSceneCollectionDto(
                name,
                name == list.Value.Current
            ))
        );
    }

    public Task<Result> SetSceneCollectionAsync(
        Guid broadcasterId,
        string sceneCollectionName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetCurrentSceneCollection",
            new() { ["sceneCollectionName"] = sceneCollectionName },
            ct
        );

    public async Task<Result<IReadOnlyList<ObsProfileDto>>> GetProfilesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<(string? Current, List<string> Names)> list = await GetNameListAsync(
            broadcasterId,
            "GetProfileList",
            "currentProfileName",
            "profiles",
            ct
        );
        if (list.IsFailure)
            return Result.Failure<IReadOnlyList<ObsProfileDto>>(
                list.ErrorMessage!,
                list.ErrorCode!
            );

        return Result.Success<IReadOnlyList<ObsProfileDto>>(
            list.Value.Names.ConvertAll(name => new ObsProfileDto(name, name == list.Value.Current))
        );
    }

    public Task<Result> SetProfileAsync(
        Guid broadcasterId,
        string profileName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "SetCurrentProfile",
            new() { ["profileName"] = profileName },
            ct
        );

    // A list request whose answer is a current name plus a JSON array of plain name strings.
    private async Task<Result<(string? Current, List<string> Names)>> GetNameListAsync(
        Guid broadcasterId,
        string requestType,
        string currentField,
        string listField,
        CancellationToken ct
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(requestType, null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<(string?, List<string>)>(status.ErrorMessage!, status.ErrorCode!);

        IReadOnlyDictionary<string, object?>? data = response.Value.ResponseData;
        string? current = data?.GetValueOrDefault(currentField) as string;
        List<string> names = [];
        if (data?.GetValueOrDefault(listField) is string listJson)
        {
            using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(listJson);
            foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
                if (item.GetString() is { Length: > 0 } name)
                    names.Add(name);
        }
        return Result.Success((current, names));
    }

    public async Task<Result<IReadOnlyList<ObsFilterDto>>> GetSourceFilterListAsync(
        Guid broadcasterId,
        string sourceName,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new(
                "GetSourceFilterList",
                new Dictionary<string, object?> { ["sourceName"] = sourceName }
            ),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<IReadOnlyList<ObsFilterDto>>(
                status.ErrorMessage!,
                status.ErrorCode!
            );

        return Result.Success<IReadOnlyList<ObsFilterDto>>(FiltersOf(response.Value));
    }

    private static List<ObsFilterDto> FiltersOf(ObsResponse response) =>
        response.ResponseData?.GetValueOrDefault("filters") switch
        {
            string filtersJson => ObsSceneLayoutParser.ParseFilters(filtersJson),
            _ => [],
        };

    public async Task<Result<string>> GetPreviewSceneAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetCurrentPreviewScene", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<string>(status.ErrorMessage!, status.ErrorCode!);

        return GetString(response.Value.ResponseData, "currentPreviewSceneName") switch
        {
            string name => Result.Success(name),
            null => Result.Failure<string>("OBS reported no preview scene.", "OBS_NO_SCENE"),
        };
    }

    public async Task<Result<ObsStudioModeStatusDto>> GetStudioModeEnabledAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> response = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetStudioModeEnabled", null),
            ct
        );
        Result status = ToStatus(response);
        if (status.IsFailure)
            return Result.Failure<ObsStudioModeStatusDto>(status.ErrorMessage!, status.ErrorCode!);

        return Result.Success(
            new ObsStudioModeStatusDto(GetBool(response.Value, "studioModeEnabled"))
        );
    }

    public async Task<Result<ObsSourceStreamState>> IsSourceOnStreamAsync(
        Guid broadcasterId,
        string sourceName,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> active = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetSourceActive", new Dictionary<string, object?> { ["sourceName"] = sourceName }),
            ct
        );
        Result status = ToStatus(active);
        if (status.IsFailure)
            return Result.Failure<ObsSourceStreamState>(status.ErrorMessage!, status.ErrorCode!);

        if (GetBool(active.Value, "videoActive"))
            return Result.Success(ObsSourceStreamState.OnStream);
        if (!GetBool(active.Value, "videoShowing"))
            return Result.Success(ObsSourceStreamState.SceneNotLive);

        // Showing but not in program: only Studio Mode's preview does that.
        Result<ObsStudioModeStatusDto> studio = await GetStudioModeEnabledAsync(broadcasterId, ct);
        if (studio.IsFailure)
            return Result.Failure<ObsSourceStreamState>(studio.ErrorMessage!, studio.ErrorCode!);
        return Result.Success(
            studio.Value.Enabled switch
            {
                true => ObsSourceStreamState.PreviewOnly,
                false => ObsSourceStreamState.SceneNotLive,
            }
        );
    }

    public Task<Result> CreateSceneAsync(
        Guid broadcasterId,
        string sceneName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "CreateScene",
            new Dictionary<string, object?> { ["sceneName"] = sceneName },
            ct
        );

    public async Task<Result<ObsBrowserSourceOutcome>> UpsertBrowserSourceAsync(
        Guid broadcasterId,
        ObsBrowserSourceSpec spec,
        CancellationToken ct = default
    )
    {
        Result<ObsResponse> listed = await _transport.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            new("GetInputList", null),
            ct
        );
        Result listStatus = ToStatus(listed);
        if (listStatus.IsFailure)
            return Result.Failure<ObsBrowserSourceOutcome>(
                listStatus.ErrorMessage!,
                listStatus.ErrorCode!
            );

        Dictionary<string, object?> settings = new()
        {
            ["url"] = spec.Url,
            ["width"] = spec.Width,
            ["height"] = spec.Height,
            ["reroute_audio"] = spec.RerouteAudio,
            ["shutdown"] = spec.ShutdownWhenHidden,
        };

        bool exists = InputNames(listed.Value).Contains(spec.InputName);
        string? refusal = spec.OverlayOnly switch
        {
            true => await ObsWidgetSourceGuard.RefusalAsync(
                request => _transport.SendAsync(broadcasterId, Guid.CreateVersion7(), request, ct),
                spec.InputName,
                listed.Value
            ),
            false => null,
        };
        if (refusal is not null)
            return Result.Failure<ObsBrowserSourceOutcome>(refusal, "VALIDATION_FAILED");

        if (exists && spec.KeepExistingSize)
        {
            settings.Remove("width");
            settings.Remove("height");
        }

        Result written = exists switch
        {
            true => await SendStatusAsync(
                broadcasterId,
                ObsWriteRequests.InputSettings(spec.InputName, settings),
                ct
            ),
            false => await SendStatusAsync(
                broadcasterId,
                "CreateInput",
                new Dictionary<string, object?>
                {
                    ["sceneName"] = spec.SceneName,
                    ["inputName"] = spec.InputName,
                    ["inputKind"] = "browser_source",
                    ["inputSettings"] = settings,
                    ["sceneItemEnabled"] = true,
                },
                ct
            ),
        };
        if (written.IsFailure)
            return Result.Failure<ObsBrowserSourceOutcome>(
                written.ErrorMessage!,
                written.ErrorCode!
            );

        return Result.Success(
            exists ? ObsBrowserSourceOutcome.Updated : ObsBrowserSourceOutcome.Created
        );
    }

    public Task<Result> AddSceneItemAsync(
        Guid broadcasterId,
        string sceneName,
        string sourceName,
        CancellationToken ct = default
    ) =>
        SendStatusAsync(
            broadcasterId,
            "CreateSceneItem",
            new Dictionary<string, object?>
            {
                ["sceneName"] = sceneName,
                ["sourceName"] = sourceName,
                ["sceneItemEnabled"] = true,
            },
            ct
        );

    private static HashSet<string> InputNames(ObsResponse response)
    {
        HashSet<string> names = [];
        if (response.ResponseData?.GetValueOrDefault("inputs") is not string json)
            return names;

        using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(json);
        foreach (System.Text.Json.JsonElement item in doc.RootElement.EnumerateArray())
            if (
                item.TryGetProperty("inputName", out System.Text.Json.JsonElement nameEl)
                && nameEl.GetString() is string name
            )
                names.Add(name);
        return names;
    }

    // ── Plumbing ────────────────────────────────────────────────────────────

    private Task<Result> SendStatusAsync(
        Guid broadcasterId,
        string requestType,
        Dictionary<string, object?>? data,
        CancellationToken ct
    ) => SendStatusAsync(broadcasterId, new ObsRequest(requestType, data), ct);

    private async Task<Result> SendStatusAsync(
        Guid broadcasterId,
        ObsRequest request,
        CancellationToken ct
    ) => ToStatus(await _transport.SendAsync(broadcasterId, Guid.CreateVersion7(), request, ct));

    private static Result ToStatus(Result<ObsResponse> response)
    {
        if (response.IsFailure)
            return Result.Failure(response.ErrorMessage!, response.ErrorCode!);
        return response.Value.Ok switch
        {
            true => Result.Success(),
            false => Result.Failure(
                response.Value.Error ?? "OBS rejected the request.",
                "OBS_ERROR"
            ),
        };
    }

    private static bool GetBool(ObsResponse? response, string key) =>
        response?.ResponseData?.GetValueOrDefault(key) is bool and true;

    private static bool GetBool(IReadOnlyDictionary<string, object?>? data, string key) =>
        data?.GetValueOrDefault(key) is bool and true;

    private static string? GetString(IReadOnlyDictionary<string, object?>? data, string key) =>
        data?.GetValueOrDefault(key) as string;

    private static long GetLong(IReadOnlyDictionary<string, object?>? data, string key) =>
        data?.GetValueOrDefault(key) is double value ? (long)value : 0;

    // GetStats fields arrive as JSON numbers, which DirectObsTransport always boxes as double
    // (see ParseRequestResponse) — these two read that common shape, one as-is and one narrowed to
    // int for the frame counters, so GetStatsAsync above stays a plain field-by-field mapping.
    private static double GetDouble(IReadOnlyDictionary<string, object?>? data, string key) =>
        data?.GetValueOrDefault(key) is double value ? value : 0;

    private static int GetInt(IReadOnlyDictionary<string, object?>? data, string key) =>
        data?.GetValueOrDefault(key) is double value ? (int)value : 0;
}
