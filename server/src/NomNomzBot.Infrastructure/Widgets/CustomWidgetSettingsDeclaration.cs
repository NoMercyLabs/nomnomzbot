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
using System.Text.RegularExpressions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// Reads the <c>settings.json</c> a self-authored widget carries at its project root and turns it into the typed
/// fields the dashboard's generic settings form renders. Labels, help and groups are the author's own text, carried as
/// <see cref="LocalizedText.Verbatim"/> so the dashboard shows it as written. Every failure names the field and the rule.
/// </summary>
public static partial class CustomWidgetSettingsDeclaration
{
    public const string FileName = "settings.json";

    public const string InvalidCode = "WIDGET_SETTINGS_INVALID";

    public const string DefaultGroupKey = "widget.custom.group.settings";

    private static readonly HashSet<string> Types =
    [
        "bool",
        "number",
        "text",
        "color",
        "time",
        "date",
        "datetime",
        "timezone",
        "duration",
        "select",
        "multiselect",
        "json",
        "list",
        "group",
    ];

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex KeyPattern();

    /// <summary>
    /// The settings a project declares, from its <c>settings.json</c> or from a <c>NomNomz.defineSettings</c> call in
    /// its code; null when it declares none. Declaring both is an error, so the form has one source.
    /// </summary>
    public static async Task<Result<IReadOnlyList<WidgetSettingsField>>?> FromProjectAsync(
        IReadOnlyDictionary<string, string> files,
        ITypeScriptStripper build,
        CancellationToken cancellationToken = default
    ) => (await ReadProjectAsync(files, build, cancellationToken))?.Fields;

    /// <summary>What a project declares. In a whole form, a setting that is not there was removed by the author.</summary>
    public sealed record ProjectSettings(
        Result<IReadOnlyList<WidgetSettingsField>> Fields,
        bool IsWholeForm
    );

    /// <summary>The same reading as <see cref="FromProjectAsync"/>, with whether the code is the whole form.</summary>
    public static async Task<ProjectSettings?> ReadProjectAsync(
        IReadOnlyDictionary<string, string> files,
        ITypeScriptStripper build,
        CancellationToken cancellationToken = default
    )
    {
        bool hasFile = files.TryGetValue(FileName, out string? declaration);
        SdkSettingsDeclaration.Declared? call = await SdkSettingsDeclaration.ReadAsync(
            files,
            build,
            cancellationToken
        );
        if (call is null)
            return hasFile ? new(Parse(declaration!), false) : null;
        if (!hasFile)
            return new(call.Fields, call.IsWholeForm);

        string message =
            $"This widget declares its settings twice: {FileName} and NomNomz.{SdkSettingsDeclaration.CallName}() in "
            + $"{call.Path}. Keep one of them.";
        Result<IReadOnlyList<WidgetSettingsField>> twice = Result.Failure<
            IReadOnlyList<WidgetSettingsField>
        >(
            message,
            InvalidCode,
            errorData: new ProjectBuildFailure([
                new(InvalidCode, message, call.Path, call.Line, null),
            ])
        );
        return new(twice, false);
    }

    public static Result<IReadOnlyList<WidgetSettingsField>> Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            // System.Text.Json counts lines and bytes in the line from 0; editors from 1.
            return Fail(
                $"{FileName} is not valid JSON: {ex.Message}",
                ex.LineNumber is { } line ? (int)line + 1 : null,
                ex.BytePositionInLine is { } column ? (int)column + 1 : null
            );
        }

        using (document)
        {
            if (
                document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("fields", out JsonElement array)
                || array.ValueKind != JsonValueKind.Array
            )
                return Fail($"{FileName} must be an object with a \"fields\" array.");

            List<WidgetSettingsField> fields = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            int index = 0;
            foreach (JsonElement element in array.EnumerateArray())
            {
                Result<WidgetSettingsField> field = ParseField(element, index++, seen);
                if (field.IsFailure)
                    return Fail(field.ErrorMessage!);
                fields.Add(field.Value);
            }

            return Result.Success<IReadOnlyList<WidgetSettingsField>>(fields);
        }
    }

    private static Result<IReadOnlyList<WidgetSettingsField>> Fail(
        string message,
        int? line = null,
        int? column = null
    ) =>
        Result.Failure<IReadOnlyList<WidgetSettingsField>>(
            message,
            InvalidCode,
            errorData: new ProjectBuildFailure([new(InvalidCode, message, FileName, line, column)])
        );

    private static Result<WidgetSettingsField> ParseField(
        JsonElement element,
        int index,
        HashSet<string> seen
    )
    {
        if (element.ValueKind != JsonValueKind.Object)
            return Bad($"field {index}", "must be an object.");

        string? key = Text(element, "key");
        if (string.IsNullOrEmpty(key))
            return Bad($"field {index}", "needs a non-empty \"key\".");

        string name = $"field \"{key}\"";
        if (!KeyPattern().IsMatch(key))
            return Bad(
                name,
                "key must start with a letter and contain only letters, digits and underscores."
            );
        if (!seen.Add(key))
            return Bad(name, "key is used twice; every key must be unique.");

        string? type = Text(element, "type");
        if (type is null || !Types.Contains(type))
            return Bad(
                name,
                $"type \"{type}\" is not allowed; use one of: {string.Join(", ", Types.Order())}."
            );

        List<WidgetSettingsFieldOption>? options = null;
        if (type is "select" or "multiselect")
        {
            options = ParseOptions(element);
            if (options.Count == 0)
                return Bad(name, $"a {type} field needs at least one option.");
        }

        element.TryGetProperty("default", out JsonElement defaultElement);
        Result<object?> defaultValue = ParseDefault(type, defaultElement, options);
        if (defaultValue.IsFailure)
            return Bad(name, defaultValue.ErrorMessage!);

        double? min = Number(element, "min");
        double? max = Number(element, "max");
        if (min is not null && max is not null && min > max)
            return Bad(name, "min must not be greater than max.");

        double? step = Number(element, "step");
        if (step is <= 0)
            return Bad(name, "step must be greater than 0.");

        Result<string?> picker = ParsePicker(element, type);
        if (picker.IsFailure)
            return Bad(name, picker.ErrorMessage!);

        Result<(string Key, string Value)?> showWhen = ParseShowWhen(element);
        if (showWhen.IsFailure)
            return Bad(name, showWhen.ErrorMessage!);

        string? help = Text(element, "help");
        return Result.Success(
            new WidgetSettingsField(
                key,
                LocalizedText.Verbatim(Text(element, "label") ?? key),
                type,
                Text(element, "group") switch
                {
                    { } group => LocalizedText.Verbatim(group),
                    _ => new(DefaultGroupKey),
                },
                defaultValue.Value,
                help is null ? null : LocalizedText.Verbatim(help),
                options,
                min,
                max,
                step,
                picker.Value,
                showWhen.Value?.Key,
                showWhen.Value?.Value
            )
        );
    }

    // { "gameType": "parachute" }: the other setting, and the value it needs for this one to show. The form compares
    // both as text, so a switch is written as true or false.
    private static Result<(string Key, string Value)?> ParseShowWhen(JsonElement element)
    {
        if (!element.TryGetProperty("showWhen", out JsonElement rule))
            return Result.Success<(string Key, string Value)?>(null);

        JsonProperty[] entries =
            rule.ValueKind == JsonValueKind.Object ? [.. rule.EnumerateObject()] : [];
        string? value = entries switch
        {
            [{ } entry] => entry.Value.ValueKind switch
            {
                JsonValueKind.String => entry.Value.GetString(),
                JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number =>
                    entry.Value.GetRawText(),
                _ => null,
            },
            _ => null,
        };
        return (value is null) switch
        {
            true => Result.Failure<(string Key, string Value)?>(
                "showWhen names one other setting and its value, like { mode: 'dark' }."
            ),
            false => Result.Success<(string Key, string Value)?>((entries[0].Name, value)),
        };
    }

    private static Result<string?> ParsePicker(JsonElement element, string type)
    {
        string? picker = Text(element, "picker");
        if (picker is null)
            return Result.Success<string?>(null);

        if (type != "text")
            return Result.Failure<string?>("picker is only allowed on a text field.");

        if (
            !PipelineActionFieldKindExtensions.TryFromWireName(
                picker,
                out PipelineActionFieldKind kind
            ) || !kind.IsResourcePicker()
        )
        {
            string allowed = string.Join(
                ", ",
                Enum.GetValues<PipelineActionFieldKind>()
                    .Where(k => k.IsResourcePicker())
                    .Select(k => k.ToWireName())
            );
            return Result.Failure<string?>(
                $"picker \"{picker}\" is not a picker kind; use one of: {allowed}."
            );
        }

        return Result.Success<string?>(kind.ToWireName());
    }

    private static Result<WidgetSettingsField> Bad(string name, string rule) =>
        Result.Failure<WidgetSettingsField>($"{name}: {rule}", InvalidCode);

    private static List<WidgetSettingsFieldOption> ParseOptions(JsonElement field)
    {
        List<WidgetSettingsFieldOption> options = [];
        if (
            !field.TryGetProperty("options", out JsonElement array)
            || array.ValueKind != JsonValueKind.Array
        )
            return options;

        foreach (JsonElement option in array.EnumerateArray())
        {
            if (option.ValueKind != JsonValueKind.Object)
                continue;
            string? value = Text(option, "value");
            if (value is not null)
                options.Add(new(value, LocalizedText.Verbatim(Text(option, "label") ?? value)));
        }

        return options;
    }

    private static Result<object?> ParseDefault(
        string type,
        JsonElement value,
        List<WidgetSettingsFieldOption>? options
    )
    {
        bool present = value.ValueKind != JsonValueKind.Undefined;
        switch (type)
        {
            case "bool":
                return (
                    present && value.ValueKind is JsonValueKind.True or JsonValueKind.False
                ) switch
                {
                    true => Result.Success<object?>(value.GetBoolean()),
                    false => Result.Failure<object?>(
                        "default must be true or false for a bool field."
                    ),
                };
            case "number" when value.ValueKind == JsonValueKind.Null:
                return Result.Success<object?>(null);
            case "number" or "duration":
                return (present && value.ValueKind == JsonValueKind.Number) switch
                {
                    true => Result.Success<object?>(value.GetDouble()),
                    false => Result.Failure<object?>(
                        $"default must be a number for a {type} field."
                    ),
                };
            case "time" or "date" or "datetime" or "timezone":
                return ParseMomentDefault(type, value);
            case "select":
                string? chosen =
                    present && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                return (chosen is not null && options!.Any(o => o.Value == chosen)) switch
                {
                    true => Result.Success<object?>(chosen),
                    false => Result.Failure<object?>(
                        "default must be the value of one of its options."
                    ),
                };
            case "multiselect":
                return ParseMultiDefault(value, options!);
            case "list":
                return ParseListDefault(value);
            case "group":
                return (value.ValueKind == JsonValueKind.Object) switch
                {
                    true => Result.Success(ToClr(value)),
                    false => Result.Failure<object?>(
                        "default must be an object for a group field."
                    ),
                };
            case "json":
                return ToClr(value) switch
                {
                    { } json => Result.Success<object?>(json),
                    _ => Result.Failure<object?>("default must be a value for a json field."),
                };
            default:
                return (present && value.ValueKind == JsonValueKind.String) switch
                {
                    true => Result.Success<object?>(value.GetString()),
                    false => Result.Failure<object?>(
                        $"default must be a string for a {type} field."
                    ),
                };
        }
    }

    private static Result<object?> ParseMomentDefault(string type, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String)
            return Result.Failure<object?>($"default must be a string for a {type} field.");

        string text = value.GetString()!;
        return WidgetSettingMoment.Problem(type, text) switch
        {
            { } problem => Result.Failure<object?>($"default {problem}"),
            _ => Result.Success<object?>(text),
        };
    }

    private static Result<object?> ParseListDefault(JsonElement value)
    {
        const string rule = "default must be an array of strings for a list field.";
        if (value.ValueKind != JsonValueKind.Array)
            return Result.Failure<object?>(rule);

        List<string> items = [];
        foreach (JsonElement item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
                return Result.Failure<object?>(rule);
            items.Add(item.GetString()!);
        }

        return Result.Success<object?>(items);
    }

    // A group default is a nested object of plain JSON values; an array of strings stays a List<string>.
    private static object? ToClr(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => ToClrList(element),
            JsonValueKind.Object => element
                .EnumerateObject()
                .ToDictionary(p => p.Name, p => ToClr(p.Value)),
            _ => null,
        };

    private static object ToClrList(JsonElement array)
    {
        List<object?> items = array.EnumerateArray().Select(ToClr).ToList();
        return items.All(i => i is string) ? items.Cast<string>().ToList() : items;
    }

    private static Result<object?> ParseMultiDefault(
        JsonElement value,
        List<WidgetSettingsFieldOption> options
    )
    {
        const string rule = "default must be an array of option values for a multiselect field.";
        if (value.ValueKind != JsonValueKind.Array)
            return Result.Failure<object?>(rule);

        List<string> chosen = [];
        foreach (JsonElement item in value.EnumerateArray())
        {
            string? text = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (text is null || !options.Any(o => o.Value == text))
                return Result.Failure<object?>(rule);
            chosen.Add(text);
        }

        return Result.Success<object?>(chosen);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;
}
