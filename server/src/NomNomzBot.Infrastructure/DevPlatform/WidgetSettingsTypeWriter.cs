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

using System.Text;
using System.Text.RegularExpressions;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// Writes <c>interface NnzWidgetSettings</c> from a widget's settings schema, so <c>NomNomz.settings</c>,
/// <c>onSettings</c> and <c>WIDGET_SETTINGS</c> carry the real setting names and value types. A member's JSDoc is
/// the label and help text when the schema carries real text; a translation key alone helps no author, so a member
/// with only keys gets no JSDoc.
/// </summary>
internal static partial class WidgetSettingsTypeWriter
{
    public const string InterfaceName = "NnzWidgetSettings";

    [GeneratedRegex("^[A-Za-z_$][A-Za-z0-9_$]*$")]
    private static partial Regex Identifier();

    /// <summary>The name a code script's settings type has: the same writer, the script's own name.</summary>
    public const string ScriptInterfaceName = "NnzScriptSettings";

    public static string Write(
        WidgetSettingsSchema schema,
        string interfaceName = InterfaceName,
        string subject = "widget"
    )
    {
        StringBuilder sb = new();
        sb.AppendLine($"/** The settings of this {subject}, from its settings schema. */");
        sb.AppendLine($"interface {interfaceName} {{");
        foreach (WidgetSettingsField field in schema.Fields)
        {
            string? doc = Doc(field);
            if (doc is not null)
                sb.AppendLine($"  /** {doc} */");
            sb.AppendLine($"  {MemberName(field.Key)}: {TsType(field)};");
        }
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>The name for a widget with no settings schema: an open record, so a source that names it compiles.</summary>
    public static string WriteOpen() =>
        $"/** The settings of this widget; it declares no schema, so any key is allowed. */\ntype {InterfaceName} = Record<string, NnzOpenSettingValue>;\n";

    private static string MemberName(string key) => Identifier().IsMatch(key) ? key : Literal(key);

    private static string TsType(WidgetSettingsField field) =>
        field.Type switch
        {
            "bool" => "boolean",
            "number" or "duration" => "number",
            "text" or "color" or "time" or "date" or "datetime" or "timezone" => "string",
            "select" => OptionUnion(field) ?? "string",
            "multiselect" => OptionUnion(field) is { } union ? $"({union})[]" : "string[]",
            "list" => "string[]",
            _ => "unknown",
        };

    private static string? OptionUnion(WidgetSettingsField field) =>
        field.Options switch
        {
            { Count: > 0 } options => string.Join(
                " | ",
                options.Select(option => Literal(option.Value))
            ),
            _ => null,
        };

    private static string Literal(string value) =>
        $"'{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal)}'";

    private static string? Doc(WidgetSettingsField field)
    {
        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(field.Label.Text))
            parts.Add(field.Label.Text.Trim().TrimEnd('.'));
        if (!string.IsNullOrWhiteSpace(field.Help?.Text))
            parts.Add(field.Help.Text.Trim());
        if (parts.Count == 0)
            return null;

        string joined = string.Join(". ", parts);
        return joined.Replace("*/", "* /", StringComparison.Ordinal).ReplaceLineEndings(" ");
    }
}
