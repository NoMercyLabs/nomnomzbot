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
using System.Text.Json;
using System.Text.RegularExpressions;
using Acornima.Ast;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// Turns the values an author writes in <c>defineSettings({ rainbow: true, speed: field.number(5) })</c> into the
/// field list <see cref="CustomWidgetSettingsDeclaration.Parse"/> checks, without running the code. The property name
/// is the key. A plain value decides the type and the default; a <c>field.kind(...)</c> call adds the rest.
/// </summary>
internal static partial class SettingsValuesJson
{
    private const string FieldObject = "field";

    private const string Pick = "pick";

    // The name of each field call and the field type it makes; pick is a text with a picker.
    private static readonly Dictionary<string, string> FieldTypes = new(StringComparer.Ordinal)
    {
        ["toggle"] = "bool",
        ["number"] = "number",
        ["text"] = "text",
        ["color"] = "color",
        ["list"] = "list",
        ["group"] = "group",
        ["select"] = "select",
        ["multiselect"] = "multiselect",
        ["json"] = "json",
        [Pick] = "text",
    };

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|_")]
    private static partial Regex WordBreak();

    public static (string? Json, ObjectExpressionJson.Problem? Problem) Convert(
        ObjectExpression form
    )
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("fields");
            foreach (Node member in form.Properties)
            {
                ObjectExpressionJson.Problem? problem = WriteField(writer, member);
                if (problem is not null)
                    return (null, problem);
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return (Encoding.UTF8.GetString(stream.ToArray()), null);
    }

    private static ObjectExpressionJson.Problem? WriteField(Utf8JsonWriter writer, Node member)
    {
        if (ObjectExpressionJson.EntryOf(member) is not { } entry)
            return ObjectExpressionJson.NotLiteral(member);

        writer.WriteStartObject();
        writer.WriteString("key", entry.Key);
        ObjectExpressionJson.Problem? problem = entry.Value is CallExpression call
            ? WriteCall(writer, entry.Key, call)
            : WritePlain(writer, entry.Key, entry.Value);
        if (problem is null)
            writer.WriteEndObject();
        return problem;
    }

    private static ObjectExpressionJson.Problem? WritePlain(
        Utf8JsonWriter writer,
        string key,
        Node value
    )
    {
        string? type = value switch
        {
            BooleanLiteral => "bool",
            NumericLiteral or UnaryExpression => "number",
            StringLiteral or TemplateLiteral => "text",
            ArrayExpression => "list",
            ObjectExpression => "group",
            _ => null,
        };
        if (type is null)
            return ObjectExpressionJson.NotLiteral(value);

        writer.WriteString("type", type);
        writer.WriteString("label", Readable(key));
        return WriteDefault(writer, value);
    }

    private static ObjectExpressionJson.Problem? WriteCall(
        Utf8JsonWriter writer,
        string key,
        CallExpression call
    )
    {
        string allowed = string.Join(", ", FieldTypes.Keys.Select(k => $"{FieldObject}.{k}"));
        if (KindOf(call.Callee) is not { } kind)
            return new(call, $"A setting is a plain value or one of these calls: {allowed}.");
        if (!FieldTypes.TryGetValue(kind, out string? type))
            return new(call, $"{FieldObject}.{kind} does not exist. Use one of: {allowed}.");
        if (call.Arguments.Count == 0)
            return new(call, $"{FieldObject}.{kind} needs a value between its brackets.");

        writer.WriteString("type", type);
        bool hasChoices = type is "select" or "multiselect";
        ObjectExpressionJson.Problem? problem =
            (kind == Pick ? WritePicker(writer, call) : WriteDefault(writer, call.Arguments[0]))
            ?? (hasChoices ? WriteChoices(writer, call) : null);
        return problem ?? WriteOptions(writer, key, call, hasChoices ? 2 : 1);
    }

    private static string? KindOf(Node callee) =>
        callee
            is MemberExpression
            {
                Computed: false,
                Property: Identifier kind,
                Object: Identifier { Name: FieldObject }
            }
            ? kind.Name
            : null;

    private static ObjectExpressionJson.Problem? WriteDefault(Utf8JsonWriter writer, Node value)
    {
        writer.WritePropertyName("default");
        return ObjectExpressionJson.WriteValue(writer, value);
    }

    // Nothing is picked until the streamer picks it.
    private static ObjectExpressionJson.Problem? WritePicker(
        Utf8JsonWriter writer,
        CallExpression call
    )
    {
        writer.WriteString("default", "");
        writer.WritePropertyName("picker");
        return ObjectExpressionJson.WriteValue(writer, call.Arguments[0]);
    }

    // ['dark', 'light']: the words the streamer sees are made from the values.
    private static ObjectExpressionJson.Problem? WriteChoiceList(
        Utf8JsonWriter writer,
        ArrayExpression choices
    )
    {
        writer.WriteStartArray("options");
        foreach (Node? choice in choices.Elements)
        {
            if (choice is not StringLiteral text)
                return ObjectExpressionJson.NotLiteral(choice ?? choices);

            writer.WriteStartObject();
            writer.WriteString("value", text.Value);
            writer.WriteString("label", Readable(text.Value));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        return null;
    }

    // { dark: 'Dark', light: 'Light' }: the saved value and the words the streamer sees.
    private static ObjectExpressionJson.Problem? WriteChoices(
        Utf8JsonWriter writer,
        CallExpression call
    )
    {
        if (call.Arguments.Count >= 2 && call.Arguments[1] is ArrayExpression list)
            return WriteChoiceList(writer, list);
        if (call.Arguments.Count < 2 || call.Arguments[1] is not ObjectExpression choices)
            return new(call, "The choices are written as { value: 'What the streamer sees' }.");

        writer.WriteStartArray("options");
        foreach (Node member in choices.Properties)
        {
            if (ObjectExpressionJson.EntryOf(member) is not { } choice)
                return ObjectExpressionJson.NotLiteral(member);

            writer.WriteStartObject();
            writer.WriteString("value", choice.Key);
            writer.WritePropertyName("label");
            ObjectExpressionJson.Problem? problem = ObjectExpressionJson.WriteValue(
                writer,
                choice.Value
            );
            if (problem is not null)
                return problem;
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        return null;
    }

    private static ObjectExpressionJson.Problem? WriteOptions(
        Utf8JsonWriter writer,
        string key,
        CallExpression call,
        int index
    )
    {
        bool labeled = false;
        if (call.Arguments.Count > index)
        {
            if (call.Arguments[index] is not ObjectExpression options)
                return ObjectExpressionJson.NotLiteral(call.Arguments[index]);

            foreach (Node member in options.Properties)
            {
                if (ObjectExpressionJson.EntryOf(member) is not { } option)
                    return ObjectExpressionJson.NotLiteral(member);

                labeled |= option.Key == "label";
                // The form's own word for a section is group.
                writer.WritePropertyName(option.Key == "section" ? "group" : option.Key);
                ObjectExpressionJson.Problem? problem = ObjectExpressionJson.WriteValue(
                    writer,
                    option.Value
                );
                if (problem is not null)
                    return problem;
            }
        }

        if (!labeled)
            writer.WriteString("label", Readable(key));
        return null;
    }

    // showNextSong reads as "Show next song".
    private static string Readable(string key)
    {
        string words = WordBreak().Replace(key, " ").Trim().ToLowerInvariant();
        return words.Length == 0 ? key : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
