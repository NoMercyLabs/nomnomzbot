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
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// The host side of <c>NomNomz.api.actions.invoke</c>: runs one pipeline action for a script through the SAME
/// owner-gated executor the widget invoke uses (<see cref="IOwnerActionService"/>). The gate key is one per
/// action type, <c>actions.invoke:&lt;type&gt;</c>, so a script is granted exactly the action types it names.
/// The guest always gets the widget result shape <c>{success, output, error, variables}</c>; a refusal or failure
/// is a result with <c>success=false</c> and also a typed <see cref="ScriptHostError"/>.
/// </summary>
public sealed class ScriptActionInvoker(
    Guid broadcasterId,
    IOwnerActionService ownerActions,
    Guid? scriptId = null
)
{
    public const string KeyPrefix = "actions.invoke:";

    private const string CallerName = "script";

    /// <summary>The result a test run returns: the call is recorded, nothing ran, so it reads as a success.</summary>
    public static string CapturedResultJson => ResultJson(true, null, null, null);

    /// <summary>The action type a gate key names, or null when the key is not an action gate key.</summary>
    public static string? ActionTypeOf(string capabilityKey) =>
        (
            capabilityKey.StartsWith(KeyPrefix, StringComparison.Ordinal)
            && capabilityKey.Length > KeyPrefix.Length
        ) switch
        {
            true => capabilityKey[KeyPrefix.Length..],
            false => null,
        };

    /// <summary>
    /// <paramref name="args"/> are the optional parameters object and the optional variables object, both JSON.
    /// </summary>
    public (string ResultJson, ScriptHostError? Error) Invoke(
        string actionType,
        IReadOnlyList<string> args,
        CancellationToken ct
    )
    {
        if (!TryParseObject(args, 0, out Dictionary<string, JsonElement>? parameters))
            return Refuse(
                new(
                    ScriptHostErrorCodes.InvalidArgument,
                    "The action parameters must be an object."
                )
            );
        if (!TryParseObject(args, 1, out Dictionary<string, JsonElement>? rawVariables))
            return Refuse(
                new(ScriptHostErrorCodes.InvalidArgument, "The action variables must be an object.")
            );

        Dictionary<string, string> variables = (rawVariables ?? []).ToDictionary(
            v => v.Key,
            v =>
                (v.Value.ValueKind == JsonValueKind.String) switch
                {
                    true => v.Value.GetString() ?? string.Empty,
                    false => v.Value.GetRawText(),
                }
        );

        Result<WidgetActionOutcome> run = ownerActions
            .RunAsync(
                new(
                    broadcasterId,
                    actionType,
                    parameters,
                    ViewerStandingClaims.Without(variables),
                    CallerName,
                    $"script-action:{broadcasterId}",
                    "script",
                    scriptId
                ),
                ct
            )
            .GetAwaiter()
            .GetResult();
        if (!run.IsSuccess)
            return Refuse(ScriptHostError.FromResult(run));

        WidgetActionOutcome outcome = run.Value;
        string json = ResultJson(
            outcome.Succeeded,
            outcome.Output,
            outcome.Error,
            outcome.Variables
        );
        return (
            json,
            outcome.Succeeded switch
            {
                true => null,
                false => ScriptHostError.FromResult(
                    Result.Failure(outcome.Error ?? $"'{actionType}' failed.", outcome.ErrorCode)
                ),
            }
        );
    }

    /// <summary>The result shape of an action that did not succeed.</summary>
    public static string FailedResultJson(string error) => ResultJson(false, null, error, null);

    private static (string ResultJson, ScriptHostError? Error) Refuse(ScriptHostError error) =>
        (FailedResultJson(error.Message), error);

    private static bool TryParseObject(
        IReadOnlyList<string> args,
        int index,
        out Dictionary<string, JsonElement>? parsed
    )
    {
        parsed = null;
        if (index >= args.Count || string.IsNullOrWhiteSpace(args[index]))
            return true;
        try
        {
            using JsonDocument document = JsonDocument.Parse(args[index]);
            if (document.RootElement.ValueKind == JsonValueKind.Null)
                return true;
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return false;
            parsed = document
                .RootElement.EnumerateObject()
                .ToDictionary(p => p.Name, p => p.Value.Clone());
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static string ResultJson(
        bool success,
        string? output,
        string? error,
        IReadOnlyDictionary<string, string>? variables
    ) =>
        JsonConvert.SerializeObject(
            new
            {
                success,
                output,
                error,
                variables = variables ?? new Dictionary<string, string>(),
            }
        );
}
