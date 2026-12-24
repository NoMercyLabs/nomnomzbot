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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Obs;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

/// <summary>Which pipeline steps can start, stop or pause the stream or a recording, read from the saved step.</summary>
public static class ObsBroadcastSteps
{
    /// <summary>The steps that always can, whatever their settings say.</summary>
    public static readonly IReadOnlyList<string> AlwaysTypes =
    [
        "obs_streaming",
        "obs_recording",
        "obs_call_vendor",
    ];

    public static bool NeedsRight(ActionDefinition step)
    {
        if (AlwaysTypes.Contains(step.Type, StringComparer.OrdinalIgnoreCase))
            return true;
        if (IsType(step, "obs_hotkey"))
            return step.GetString("hotkey_name") is { } name
                && (IsFilledInLater(name) || ObsBroadcastRequests.IsBroadcastHotkey(name));
        if (IsType(step, "obs_request"))
            return step.GetString("request_type") is { } type
                && (
                    IsFilledInLater(type)
                    || ObsBroadcastRequests.NeedsRight(
                        new(type.Trim(), ObsRequestAction.ReadDataObject(step, "request_data"))
                    )
                );
        return IsType(step, "obs_request_batch")
            && ObsRequestBatchAction.ReadRequests(step) is { IsSuccess: true } batch
            && batch.Value.Exists(ObsBroadcastRequests.NeedsRight);
    }

    // The engine finds an action by its type without looking at capitals, so this does too.
    private static bool IsType(ActionDefinition step, string type) =>
        string.Equals(step.Type, type, StringComparison.OrdinalIgnoreCase);

    // A name with a placeholder gets its value when the step runs, so at the save it can still become any name.
    private static bool IsFilledInLater(string value) => value.Contains('{');
}
