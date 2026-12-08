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

using FluentAssertions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Localization;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>The bot reads a shipped widget's form from its own TypeScript, without esbuild.</summary>
public sealed class FirstPartyWidgetSettingsTests
{
    [Fact]
    public void The_call_is_read_past_type_arguments_brackets_in_texts_and_the_code_after_it()
    {
        IReadOnlyList<WidgetSettingsField> fields = FirstPartyWidgetSettings.Read(
            "test",
            """
            <!-- defineSettings makes the form, <style> is at the bottom. -->
            <script setup lang="ts">
            const settings = NomNomz.defineSettings({
              mode: field.select('dark', ['dark', 'veryLight']),
              title: field.text('a ) > b'),
              maps: field.json<Record<string, Array<string>>>({ a: ['x'] }, { showWhen: { mode: 'dark' } }),
            });
            const later = ref<string[]>([]) as Ref<string[]>;
            </script>
            """
        );

        fields
            .Select(f => (f.Key, f.Type))
            .Should()
            .Equal(("mode", "select"), ("title", "text"), ("maps", "json"));
        fields[0].Options!.Select(o => o.Label.Text).Should().Equal("Dark", "Very light");
        fields[1].Default.Should().Be("a ) > b");
        fields[2]
            .Default.Should()
            .BeEquivalentTo(new Dictionary<string, object> { ["a"] = new List<string> { "x" } });
        (fields[2].ShowWhenKey, fields[2].ShowWhenValue).Should().Be(("mode", "dark"));
    }

    [Theory]
    [InlineData("const a = 1;", "no NomNomz.defineSettings(")]
    [InlineData("NomNomz.defineSettings({ size: start })", "start")]
    [InlineData("NomNomz.defineSettings({ size: ", "cannot be read")]
    [InlineData("NomNomz.defineSettings({ a: field.text('', { showWhen: {} }) })", "showWhen")]
    public void A_form_that_cannot_be_read_throws(string source, string word)
    {
        Action read = () => FirstPartyWidgetSettings.Read("test", source);

        read.Should().Throw<InvalidOperationException>().WithMessage($"*{word}*");
    }

    [Theory]
    [InlineData("tts_caption", null, null, "bottom")]
    [InlineData("tts_caption", "", "top", "top")]
    [InlineData("poll_prediction", null, "right", "right")]
    [InlineData("poll_prediction", "top-left", "right", "top-left")]
    public void An_old_widget_keeps_its_place(
        string key,
        string? anchor,
        string? position,
        string expected
    )
    {
        Dictionary<string, object> saved = [];
        if (anchor is not null)
            saved["anchor"] = anchor;
        if (position is not null)
            saved["position"] = position;
        Dictionary<string, object> effective = Effective(key, saved);

        FirstPartyWidgetCatalogue.KeepPlace(key, saved, effective);

        effective["anchor"].Should().Be(expected);
    }

    // 47 of the 49 live alert widgets had no saved edge distance on 2026-12-08, and sat 4 px from the edge.
    [Theory]
    [InlineData(null, 86, 4)]
    [InlineData(86, 86, 86)]
    [InlineData(null, 40, 40)]
    public void Alerts_without_a_saved_edge_distance_do_not_move(int? saved, int code, int expected)
    {
        Dictionary<string, object> settings = [];
        if (saved is { } distance)
            settings["edgeOffset"] = distance;
        Dictionary<string, object> effective = new(settings) { ["edgeOffset"] = code };

        FirstPartyWidgetCatalogue.KeepPlace("alerts", settings, effective);

        effective["edgeOffset"].Should().Be(expected);
    }

    // Owner, 2026-12-08: "all these settings should be exposed as real code, nothing should be obfuscated or excluded".
    [Fact]
    public void The_code_of_every_shipped_widget_holds_the_words_the_form_shows()
    {
        List<string> differences = [];
        foreach (WidgetSettingsSchema schema in new WidgetSettingsSchemaProvider().GetAll())
        {
            List<WidgetSettingsField> code =
            [
                .. FirstPartyWidgetSettings.FieldsOf(schema.WidgetKey),
            ];
            for (int i = 0; i < code.Count; i++)
            {
                string place = $"{schema.WidgetKey}.{code[i].Key}";
                WidgetSettingsField form = schema.Fields[i];
                Compare(place, code[i].Label, form.Label);
                Compare(place, code[i].Help, form.Help);
                Compare(place, code[i].Group, form.Group);
                foreach (
                    (WidgetSettingsFieldOption written, WidgetSettingsFieldOption shown) in (
                        code[i].Options ?? []
                    ).Zip(form.Options ?? [])
                )
                    Compare($"{place}.{written.Value}", written.Label, shown.Label);
            }
        }

        differences.Should().BeEmpty();

        void Compare(string place, LocalizedText? written, LocalizedText? shown)
        {
            string? text = shown is null ? null : EnglishStrings.Find(shown.Key);
            if (written?.Text != text)
                differences.Add(
                    $"{place}: the code says '{written?.Text}', the form says '{text}'"
                );
        }
    }

    private static Dictionary<string, object> Effective(
        string key,
        Dictionary<string, object> saved
    )
    {
        Dictionary<string, object> effective = FirstPartyWidgetSettings.DefaultsOf(key);
        foreach ((string name, object value) in saved)
            effective[name] = value;
        return effective;
    }

    [Fact]
    public void An_older_copy_without_words_in_its_code_shows_the_shipped_words()
    {
        WidgetSettingsField form = new WidgetSettingsSchemaProvider()
            .GetByKey("now_playing")!
            .Fields.Single(f => f.Key == "layout");
        WidgetSettingsField shipped = FirstPartyWidgetSettings
            .FieldsOf("now_playing")
            .Single(f => f.Key == "layout");
        WidgetSettingsField older = FirstPartyWidgetSettings
            .Read(
                "now_playing",
                "NomNomz.defineSettings({ layout: field.select('pill', ['pill', 'card'], { section: 'appearance' }) })"
            )
            .Single();

        WidgetSettingsField shown = FirstPartyWidgetWords.Installed(form, shipped, older);

        shown.Should().BeEquivalentTo(form);
        FirstPartyWidgetWords.IsWordless(older).Should().BeTrue();
        FirstPartyWidgetWords.IsWordless(shipped).Should().BeFalse();
    }

    [Fact]
    public void An_installed_copy_keeps_the_translated_words_until_its_own_code_changes_them()
    {
        WidgetSettingsField form = new WidgetSettingsSchemaProvider()
            .GetByKey("goal_bar")!
            .Fields.Single(f => f.Key == "metric");
        WidgetSettingsField shipped = FirstPartyWidgetSettings
            .FieldsOf("goal_bar")
            .Single(f => f.Key == "metric");
        WidgetSettingsField edited = shipped with { Label = new("x", "My goal") };

        FirstPartyWidgetWords.Installed(form, shipped, shipped).Should().Be(form);
        FirstPartyWidgetWords.Installed(form, shipped, edited).Label.Text.Should().Be("My goal");
    }
}
