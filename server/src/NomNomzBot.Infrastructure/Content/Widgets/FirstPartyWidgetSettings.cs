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

using System.Collections.Concurrent;
using System.Reflection;
using Acornima;
using Acornima.Ast;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// Reads a shipped widget's source and the settings its own <c>NomNomz.defineSettings</c> call declares. The call is
/// read token by token and handed to the reader custom widgets use, so no esbuild process runs. A call that cannot
/// be read throws: a shipped widget never gets an empty form.
/// </summary>
internal static class FirstPartyWidgetSettings
{
    private const string CallStart = "NomNomz.defineSettings(";

    private static readonly ConcurrentDictionary<
        string,
        IReadOnlyList<WidgetSettingsField>
    > Declared = new(StringComparer.Ordinal);

    /// <summary>The fields the shipped widget declares, with the words its code makes up.</summary>
    public static IReadOnlyList<WidgetSettingsField> FieldsOf(string widgetKey) =>
        Declared.GetOrAdd(widgetKey, key => Read(key, SourceOf(key)));

    /// <summary>The start value of each declared setting. A whole number is an int, as the stored settings have it.</summary>
    public static Dictionary<string, object> DefaultsOf(string widgetKey) =>
        FieldsOf(widgetKey).ToDictionary(field => field.Key, field => Stored(field.Default));

    /// <summary>The embedded source of a shipped widget.</summary>
    public static string SourceOf(string widgetKey)
    {
        Assembly assembly = typeof(FirstPartyWidgetSettings).Assembly;
        string resourceName = $"NomNomzBot.Infrastructure.Content.Widgets.Assets.{widgetKey}.vue";
        using System.IO.Stream stream =
            assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded first-party widget asset '{resourceName}' was not found in {assembly.GetName().Name}."
            );
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    internal static IReadOnlyList<WidgetSettingsField> Read(string widgetKey, string source)
    {
        int start = source.IndexOf(CallStart, StringComparison.Ordinal);
        if (start < 0)
            throw Unreadable(widgetKey, $"it has no {CallStart}...) call.");

        Expression call;
        try
        {
            call = new Parser().ParseExpression(CallText(source[start..]));
        }
        catch (ParseErrorException error)
        {
            throw Unreadable(widgetKey, error.Message);
        }

        Result<IReadOnlyList<WidgetSettingsField>> fields = SdkSettingsDeclaration.ReadCall(
            $"{widgetKey}.vue",
            (CallExpression)call
        );
        return fields.IsSuccess switch
        {
            true => fields.Value,
            false => throw Unreadable(widgetKey, fields.ErrorMessage ?? ""),
        };
    }

    // The call up to its closing bracket. A type argument (field.json<Colors>) is TypeScript, so it becomes spaces.
    private static string CallText(string code)
    {
        Tokenizer tokenizer = new(code);
        char[] text = code.ToCharArray();
        int brackets = 0;
        int angles = 0;
        for (
            Token token = tokenizer.GetToken();
            token.Kind != TokenKind.EOF;
            token = tokenizer.GetToken()
        )
        {
            string written = code[token.Start..token.End];
            angles += AngleChange(written);
            if (angles > 0 || written.All(letter => letter == '>'))
            {
                Array.Fill(text, ' ', token.Start, token.End - token.Start);
                continue;
            }

            brackets += written switch
            {
                "(" => 1,
                ")" => -1,
                _ => 0,
            };
            if (written == ")" && brackets == 0)
                return new(text, 0, token.End);
        }

        return code;
    }

    private static int AngleChange(string token) =>
        token switch
        {
            "<" => 1,
            ">" => -1,
            ">>" => -2,
            ">>>" => -3,
            _ => 0,
        };

    // A number that starts empty is stored as an empty text, as the form sends it.
    private static object Stored(object? value) =>
        value is double number && number == Math.Truncate(number) ? (int)number : value ?? "";

    private static InvalidOperationException Unreadable(string widgetKey, string why) =>
        new($"The settings of first-party widget '{widgetKey}' cannot be read: {why}");
}
