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
using System.Text.Json.Nodes;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// The settings of a code script, on the two sides of the generated form. The schema is the field list a published
/// version declared (stored on the version as JSON in the widget settings contract); the values are what the streamer
/// chose (stored on the script as one JSON object). This type reads the schema, checks a values save against it, and
/// merges defaults with saved values into the <c>NomNomz.settings</c> a run sees.
/// </summary>
internal static class CodeScriptSettings
{
    public const string InvalidCode = "VALIDATION_FAILED";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string? SerializeSchema(IReadOnlyList<WidgetSettingsField>? fields) =>
        fields is null ? null : JsonSerializer.Serialize(fields, Json);

    /// <summary>The fields a version declared; an empty list when it declares none or the stored text is unreadable.</summary>
    public static IReadOnlyList<WidgetSettingsField> ReadSchema(string? schemaJson)
    {
        if (string.IsNullOrWhiteSpace(schemaJson))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<WidgetSettingsField>>(schemaJson, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The values the streamer saved, as plain CLR values (text, number, bool, list, map).</summary>
    public static IReadOnlyDictionary<string, object?> ReadValues(string? valuesJson)
    {
        Dictionary<string, object?> values = [];
        if (string.IsNullOrWhiteSpace(valuesJson))
            return values;

        try
        {
            using JsonDocument document = JsonDocument.Parse(valuesJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return values;

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
                values[property.Name] = ToClr(property.Value);
        }
        catch (JsonException)
        {
            return new Dictionary<string, object?>();
        }

        return values;
    }

    /// <summary>
    /// Checks a values save against the declared fields. Every key must be a declared field, and every value must fit
    /// its field: the right JSON type, inside min and max, one of the options. The first problem is the failure.
    /// </summary>
    public static Result<string> Validate(
        IReadOnlyList<WidgetSettingsField> fields,
        IReadOnlyDictionary<string, object?> values
    )
    {
        Dictionary<string, WidgetSettingsField> byKey = fields.ToDictionary(f => f.Key);
        JsonObject saved = [];
        foreach ((string key, object? value) in values)
        {
            if (!byKey.TryGetValue(key, out WidgetSettingsField? field))
                return Result.Failure<string>(
                    $"\"{key}\" is not a setting this script declares.",
                    InvalidCode
                );

            JsonElement element = JsonSerializer.SerializeToElement(value, Json);
            string? problem = Problem(field, element);
            if (problem is not null)
                return Result.Failure<string>($"{key}: {problem}", InvalidCode);

            saved[key] = JsonNode.Parse(element.GetRawText());
        }

        return Result.Success(saved.ToJsonString());
    }

    /// <summary>The <c>NomNomz.settings</c> of a run: each field's declared default, with the saved value on top.</summary>
    public static string Effective(string? schemaJson, string? valuesJson)
    {
        JsonObject effective = [];
        foreach (WidgetSettingsField field in ReadSchema(schemaJson))
            if (field.Default is not null)
                effective[field.Key] = JsonSerializer.SerializeToNode(field.Default, Json);

        HashSet<string> declared = ReadSchema(schemaJson).Select(f => f.Key).ToHashSet();
        foreach ((string key, object? value) in ReadValues(valuesJson))
            if (declared.Contains(key))
                effective[key] = JsonSerializer.SerializeToNode(value, Json);

        return effective.ToJsonString();
    }

    private static string? Problem(WidgetSettingsField field, JsonElement value) =>
        field.Type switch
        {
            "bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? null
                : "must be true or false.",
            "number" or "duration" => NumberProblem(field, value),
            "time" or "date" or "datetime" or "timezone" => MomentProblem(field, value),
            "select" => value.ValueKind == JsonValueKind.String && IsOption(field, value)
                ? null
                : "must be the value of one of its options.",
            "multiselect" => MultiProblem(field, value),
            "list" => StringArrayProblem(value) is null ? null : "must be a list of text values.",
            "group" => value.ValueKind == JsonValueKind.Object ? null : "must be an object.",
            _ => value.ValueKind == JsonValueKind.String ? null : "must be text.",
        };

    private static string? MomentProblem(WidgetSettingsField field, JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => WidgetSettingMoment.Problem(field.Type, value.GetString()!),
            _ => "must be text.",
        };

    private static string? NumberProblem(WidgetSettingsField field, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
            return "must be a number.";

        double number = value.GetDouble();
        if (field.Min is { } min && number < min)
            return $"must be at least {min}.";

        return field.Max is { } max && number > max ? $"must be at most {max}." : null;
    }

    private static string? MultiProblem(WidgetSettingsField field, JsonElement value)
    {
        if (StringArrayProblem(value) is not null)
            return "must be a list of option values.";

        return value.EnumerateArray().All(item => IsOption(field, item))
            ? null
            : "must only hold values of its options.";
    }

    private static string? StringArrayProblem(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array
        && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String)
            ? null
            : "not a list of text values.";

    private static bool IsOption(WidgetSettingsField field, JsonElement value) =>
        field.Options?.Any(o => o.Value == value.GetString()) == true;

    private static object? ToClr(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => element.EnumerateArray().Select(ToClr).ToList(),
            JsonValueKind.Object => element
                .EnumerateObject()
                .ToDictionary(p => p.Name, p => ToClr(p.Value)),
            _ => null,
        };
}
