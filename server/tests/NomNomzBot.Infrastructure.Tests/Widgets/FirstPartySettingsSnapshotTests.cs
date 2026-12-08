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

using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Compares the settings form and the start settings of every shipped widget with a committed file. Each number and
/// text carries its CLR type, so an int that becomes a double fails too.
/// </summary>
public sealed class FirstPartySettingsSnapshotTests
{
    // Set it to write the file again, only when a form is meant to change.
    private const string WriteEnvVar = "NNZ_WRITE_SETTINGS_SNAPSHOT";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string SnapshotPath { get; } =
        Path.GetFullPath(
            Path.Combine(
                WidgetAssetPaths.AssetsDirectory,
                "../../../../../tests/NomNomzBot.Infrastructure.Tests/Widgets/first-party-settings.snapshot.json"
            )
        );

    [Fact]
    public void Every_form_and_every_start_setting_is_the_committed_one()
    {
        string actual = Dump();

        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(WriteEnvVar)))
            File.WriteAllText(SnapshotPath, actual);

        actual.Should().Be(File.ReadAllText(SnapshotPath).ReplaceLineEndings("\n"));
    }

    private static string Dump()
    {
        Dictionary<string, object> dump = new()
        {
            ["schemas"] = new WidgetSettingsSchemaProvider().GetAll().Select(Schema).ToList(),
            ["defaultSettings"] = FirstPartyWidgetCatalogue.All.ToDictionary(
                widget => widget.Key,
                widget => Typed(Sorted(widget.DefaultSettings))
            ),
        };
        return JsonSerializer.Serialize(dump, Options) + "\n";
    }

    private static object Schema(WidgetSettingsSchema schema) =>
        new
        {
            schema.WidgetKey,
            schema.Name,
            schema.EventSubscriptions,
            Fields = schema.Fields.Select(Field).ToList(),
        };

    private static object Field(WidgetSettingsField field) =>
        new { Field = field with { Default = null }, Default = Typed(field.Default) };

    // The order of a settings dictionary has no meaning; the order inside one value does.
    private static Dictionary<string, object> Sorted(Dictionary<string, object> settings) =>
        settings.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary();

    private static object? Typed(object? value) =>
        value switch
        {
            null => null,
            IDictionary<string, object> map => map.ToDictionary(
                pair => pair.Key,
                pair => Typed(pair.Value)
            ),
            string text => $"String {text}",
            System.Collections.IEnumerable list => list.Cast<object?>().Select(Typed).ToList(),
            IFormattable number =>
                $"{value.GetType().Name} {number.ToString(null, System.Globalization.CultureInfo.InvariantCulture)}",
            _ => $"{value.GetType().Name} {value}",
        };
}
