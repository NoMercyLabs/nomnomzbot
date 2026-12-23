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

using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using NomNomzBot.Application.AutomationApi.Dtos;

namespace NomNomzBot.Infrastructure.AutomationApi.Stream;

/// <summary>
/// Reads an <c>invoke</c> frame as the REST invoke body. The frame's <c>id</c> is the answer's correlation id,
/// so the body's <c>id</c> travels as <c>targetId</c>. Numbers in <c>args</c> and <c>variables</c> still count
/// as text, as they did before the frame and the body were one shape.
/// </summary>
internal static class AutomationInvokeFrame
{
    /// <returns>Null when a field breaks the length rules REST enforces.</returns>
    /// <exception cref="JsonException">A field has a form REST refuses, such as a bad id.</exception>
    public static AutomationInvokeRequest? Read(JsonElement frame, JsonSerializerOptions rest)
    {
        Dictionary<string, object?> body = [];
        foreach (JsonProperty property in frame.EnumerateObject())
            body[property.Name] = property.Value;

        body.Remove("id");
        if (body.Remove("targetId", out object? targetId))
            body["id"] = targetId;

        if (body.Remove("args", out object? args) && args is JsonElement list)
        {
            if (list.ValueKind == JsonValueKind.Array)
                body["args"] = list.EnumerateArray().Select(a => a.ToString()).ToList();
        }

        if (body.Remove("variables", out object? variables) && variables is JsonElement map)
        {
            if (map.ValueKind == JsonValueKind.Object)
                body["variables"] = map.EnumerateObject()
                    .GroupBy(v => v.Name)
                    .ToDictionary(g => g.Key, g => g.Last().Value.ToString());
        }

        if (body.TryGetValue("pipelineId", out object? pipelineId) && IsEmpty(pipelineId))
            body.Remove("pipelineId");

        AutomationInvokeRequest request = JsonSerializer
            .SerializeToElement(body, rest)
            .Deserialize<AutomationInvokeRequest>(rest)!;

        return Validator.TryValidateObject(request, new(request), null, true) switch
        {
            true => request,
            false => null,
        };
    }

    private static bool IsEmpty(object? value) =>
        value is JsonElement { ValueKind: JsonValueKind.String } text && text.GetString() == "";
}
