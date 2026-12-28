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

using System.Globalization;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Localization;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// Turns typed text into the value of one overlay setting. Text that does not fit the kind of the setting is
/// refused with a sentence that says what does fit.
/// </summary>
internal static class WidgetSettingValue
{
    /// <summary>True for a setting that holds one value; a list or a group cannot be typed as one text.</summary>
    public static bool IsSingle(WidgetSettingsField field) =>
        field.Type is not ("multiselect" or "list" or "group" or "json");

    /// <summary>
    /// The name the settings form shows in <paramref name="language"/> (English when null); the key when it has
    /// no words.
    /// </summary>
    public static string NameOf(WidgetSettingsField field, string? language = null) =>
        field.Label.Text ?? ReaderStrings.Find(language, field.Label.Key) ?? field.Key;

    public static Result<object?> Read(WidgetSettingsField field, string text)
    {
        if (!IsSingle(field))
            return Refused(field, "holds more than one value. Change it on the Overlays page.");

        return field.Type switch
        {
            "bool" => ReadSwitch(field, text),
            "number" or "duration" => ReadNumber(field, text),
            "select" => ReadChoice(field, text),
            "color" => ReadColor(field, text),
            _ => WidgetSettingMoment.Problem(field.Type, text) switch
            {
                { } problem => Refused(field, problem),
                null => Result.Success<object?>(text),
            },
        };
    }

    private static Result<object?> ReadSwitch(WidgetSettingsField field, string text) =>
        text.ToLowerInvariant() switch
        {
            "on" or "true" => Result.Success<object?>(true),
            "off" or "false" => Result.Success<object?>(false),
            _ => Refused(field, "must be on or off."),
        };

    private static Result<object?> ReadNumber(WidgetSettingsField field, string text)
    {
        bool isNumber = double.TryParse(
            text,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out double number
        );
        if (!isNumber || !double.IsFinite(number))
            return Refused(field, "must be a number like 5 or 0.5.");
        if (field.Min is { } min && number < min)
            return Refused(field, $"must be {Written(min)} or more.");
        if (field.Max is { } max && number > max)
            return Refused(field, $"must be {Written(max)} or less.");

        return Result.Success<object?>(number);
    }

    private static Result<object?> ReadChoice(WidgetSettingsField field, string text)
    {
        IReadOnlyList<WidgetSettingsFieldOption> choices = field.Options ?? [];
        WidgetSettingsFieldOption? chosen = choices.FirstOrDefault(choice =>
            string.Equals(choice.Value, text, StringComparison.OrdinalIgnoreCase)
        );
        return chosen switch
        {
            null => Refused(
                field,
                $"must be one of: {string.Join(", ", choices.Select(choice => choice.Value))}."
            ),
            _ => Result.Success<object?>(chosen.Value),
        };
    }

    // An empty color means the color of the theme, the same as a cleared box in the settings form.
    private static Result<object?> ReadColor(WidgetSettingsField field, string text) =>
        (text.Length == 0 || OverlayThemeColorService.HexColor().IsMatch(text)) switch
        {
            true => Result.Success<object?>(text),
            false => Refused(field, "must be a color like #ff8800."),
        };

    private static string Written(double number) => number.ToString(CultureInfo.InvariantCulture);

    private static Result<object?> Refused(WidgetSettingsField field, string rule) =>
        Result.Failure<object?>($"The setting '{NameOf(field)}' {rule}", "VALIDATION_FAILED");
}
