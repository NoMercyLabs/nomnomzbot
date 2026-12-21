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

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// A check made in the editor: <c>{ "type": "group", "match": "any"|"all", "rules": [...] }</c>.
/// It travels as one condition, so save, drafts, the cache route and both engine routes keep it whole.
/// </summary>
public static class PipelineCheckGroup
{
    public const string Type = "group";
    private const string MatchKey = "match";
    private const string RulesKey = "rules";
    private const string TypeKey = "type";

    public static bool IsGroup(ConditionDefinition condition) =>
        string.Equals(condition.Type, Type, StringComparison.OrdinalIgnoreCase);

    /// <summary>True for "any"; every other value means "all".</summary>
    public static bool MatchesAny(ConditionDefinition group) =>
        string.Equals(group.GetString(MatchKey), "any", StringComparison.OrdinalIgnoreCase);

    /// <summary>A group with no rules: new checks of this shape are refused at save.</summary>
    public static bool IsEmpty(ConditionDefinition condition) =>
        IsGroup(condition) && RulesOf(condition).Count == 0;

    public static IReadOnlyList<ConditionDefinition> RulesOf(ConditionDefinition group)
    {
        if (
            group.Parameters is null
            || !group.Parameters.TryGetValue(RulesKey, out JsonElement rules)
            || rules.ValueKind != JsonValueKind.Array
        )
            return [];

        return [.. rules.EnumerateArray().Select(ToRule).OfType<ConditionDefinition>()];
    }

    private static ConditionDefinition? ToRule(JsonElement rule)
    {
        if (
            rule.ValueKind != JsonValueKind.Object
            || !rule.TryGetProperty(TypeKey, out JsonElement type)
            || type.ValueKind != JsonValueKind.String
        )
            return null;

        return new()
        {
            Type = type.GetString() ?? string.Empty,
            Parameters = rule.EnumerateObject()
                .Where(property => property.Name != TypeKey)
                .ToDictionary(property => property.Name, property => property.Value.Clone()),
        };
    }
}
