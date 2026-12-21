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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// The one mapping between a wire <see cref="ConditionDefinition"/> and a stored
/// <see cref="PipelineStepCondition"/> row. Save, draft, graph rebuild and both engine routes use it,
/// so a check's own settings (min_role, chance, ...) survive every hop.
/// </summary>
public static class PipelineConditionRows
{
    private const string OperatorKey = "operator";
    private const string LeftKey = "left";
    private const string RightKey = "right";
    private const string NegateKey = "negate";

    private static readonly HashSet<string> OperandKeys = new(StringComparer.Ordinal)
    {
        OperatorKey,
        LeftKey,
        RightKey,
        NegateKey,
    };

    /// <summary>Builds the leaf row for a wire condition.</summary>
    public static PipelineStepCondition ToRow(
        ConditionDefinition condition,
        Guid stepId,
        Guid broadcasterId
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            PipelineStepId = stepId,
            BroadcasterId = broadcasterId,
            ConditionType = condition.Type,
            Operator = condition.GetString(OperatorKey) ?? "eq",
            LeftOperand = condition.GetString(LeftKey) ?? string.Empty,
            RightOperand = condition.GetString(RightKey) ?? string.Empty,
            ParametersJson = SettingsJson(condition),
            Negate = IsNegated(condition),
            Order = 0,
        };

    /// <summary>Builds the runtime condition for a stored leaf row, Not included.</summary>
    public static ConditionDefinition ToDefinition(PipelineStepCondition row) =>
        new() { Type = row.ConditionType, Parameters = ParametersOf(row) };

    /// <summary>The graph node of a stored leaf row: its type plus every parameter.</summary>
    public static Dictionary<string, JsonElement> ToGraphNode(PipelineStepCondition row)
    {
        Dictionary<string, JsonElement> node = ParametersOf(row);
        node["type"] = JsonSerializer.SerializeToElement(row.ConditionType);
        return node;
    }

    private static Dictionary<string, JsonElement> ParametersOf(PipelineStepCondition row)
    {
        Dictionary<string, JsonElement> parameters = ReadSettings(row.ParametersJson);
        parameters[OperatorKey] = JsonSerializer.SerializeToElement(row.Operator ?? "eq");
        parameters[LeftKey] = JsonSerializer.SerializeToElement(row.LeftOperand ?? string.Empty);
        parameters[RightKey] = JsonSerializer.SerializeToElement(row.RightOperand ?? string.Empty);
        parameters[NegateKey] = JsonSerializer.SerializeToElement(row.Negate);
        return parameters;
    }

    /// <summary>True when the condition asks for its answer to be turned around (Not).</summary>
    public static bool IsNegated(ConditionDefinition condition) =>
        condition.Parameters is not null
        && condition.Parameters.TryGetValue(NegateKey, out JsonElement negate)
        && (
            negate.ValueKind == JsonValueKind.True
            || (
                negate.ValueKind == JsonValueKind.String
                && string.Equals(negate.GetString(), "true", StringComparison.OrdinalIgnoreCase)
            )
        );

    private static string? SettingsJson(ConditionDefinition condition)
    {
        Dictionary<string, JsonElement> settings = (condition.Parameters ?? [])
            .Where(pair => !OperandKeys.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        return settings.Count switch
        {
            0 => null,
            _ => JsonSerializer.Serialize(settings),
        };
    }

    private static Dictionary<string, JsonElement> ReadSettings(string? json) =>
        string.IsNullOrEmpty(json) switch
        {
            true => [],
            false => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [],
        };
}
