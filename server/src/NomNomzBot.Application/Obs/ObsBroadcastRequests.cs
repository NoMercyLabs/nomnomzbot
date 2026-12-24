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

using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Application.Obs;

/// <summary>
/// The one rule that says which OBS requests can start, stop or pause the stream or the recording, and so
/// need <see cref="ActionKey"/>.
/// </summary>
public static class ObsBroadcastRequests
{
    public const string ActionKey = "obs:control:broadcast";

    /// <summary>
    /// The requests that always need the right. A vendor call and a key sequence are here because nothing in
    /// them says what they will do; the output requests because the stream itself is an output.
    /// </summary>
    private static readonly HashSet<string> Requests = new(StringComparer.OrdinalIgnoreCase)
    {
        "StartStream",
        "StopStream",
        "ToggleStream",
        "StartRecord",
        "StopRecord",
        "ToggleRecord",
        "PauseRecord",
        "ResumeRecord",
        "ToggleRecordPause",
        "SplitRecordFile",
        "StartOutput",
        "StopOutput",
        "ToggleOutput",
        "CallVendorRequest",
        "TriggerHotkeyByKeySequence",
    };

    public static bool NeedsRight(ObsRequest request)
    {
        if (Requests.Contains(request.RequestType))
            return true;
        if (!request.RequestType.Equals("TriggerHotkeyByName", StringComparison.OrdinalIgnoreCase))
            return false;

        string? hotkey = request.RequestData?.GetValueOrDefault("hotkeyName")?.ToString();
        return string.IsNullOrEmpty(hotkey) || IsBroadcastHotkey(hotkey);
    }

    /// <summary>
    /// OBS names its own hotkeys <c>OBSBasic.StopStreaming</c>, <c>OBSBasic.PauseRecording</c> and so on. A plugin
    /// or script names its hotkeys freely, so any name that speaks of a stream or a recording needs the right.
    /// The <c>libobs.</c> hotkeys act on a source and can carry its name ("Starting stream"), so they do not.
    /// </summary>
    public static bool IsBroadcastHotkey(string hotkeyName)
    {
        if (hotkeyName.StartsWith("libobs.", StringComparison.OrdinalIgnoreCase))
            return false;
        return hotkeyName.Contains("stream", StringComparison.OrdinalIgnoreCase)
            || hotkeyName.Contains("record", StringComparison.OrdinalIgnoreCase)
            || hotkeyName.Equals("OBSBasic.SplitFile", StringComparison.OrdinalIgnoreCase);
    }
}
