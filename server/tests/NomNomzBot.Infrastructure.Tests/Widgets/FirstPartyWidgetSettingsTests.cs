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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Content.Widgets;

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
        Dictionary<string, object> settings = [];
        if (anchor is not null)
            settings["anchor"] = anchor;
        if (position is not null)
            settings["position"] = position;

        FirstPartyWidgetCatalogue.FillPlace(key, settings);

        settings["anchor"].Should().Be(expected);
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
