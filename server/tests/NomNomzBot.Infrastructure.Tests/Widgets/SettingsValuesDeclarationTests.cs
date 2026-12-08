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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// <c>defineSettings({ rainbow: true, speed: field.number(5, { max: 10 }) })</c>: the property name is the key, a plain
/// value gives the control and the default, and a <c>field</c> call adds what a plain value cannot say. The bot reads
/// both from the source and never runs them.
/// </summary>
public sealed class SettingsValuesDeclarationTests
{
    private static async Task<Result<IReadOnlyList<WidgetSettingsField>>> ReadAsync(string form)
    {
        Dictionary<string, string> files = new()
        {
            ["index.html"] =
                $"<script>\nconst settings = NomNomz.defineSettings({form});\n</script>",
        };
        return (
            await CustomWidgetSettingsDeclaration.FromProjectAsync(
                files,
                Substitute.For<ITypeScriptStripper>()
            )
        )!;
    }

    [Fact]
    public async Task A_plain_value_gives_the_control_the_default_and_a_readable_label()
    {
        Result<IReadOnlyList<WidgetSettingsField>> read = await ReadAsync(
            "{ showNextSong: true, speed: -5, title: 'Hi', words: ['a', 'b'], timings: { fadeIn: 500 } }"
        );

        read.IsSuccess.Should().BeTrue(read.ErrorMessage);
        read.Value.Select(f => (f.Key, f.Type, f.Label.Text))
            .Should()
            .Equal(
                ("showNextSong", "bool", "Show next song"),
                ("speed", "number", "Speed"),
                ("title", "text", "Title"),
                ("words", "list", "Words"),
                ("timings", "group", "Timings")
            );
        read.Value[0].Default.Should().Be(true);
        read.Value[1].Default.Should().Be(-5d);
        read.Value[3].Default.Should().BeEquivalentTo(new[] { "a", "b" });
        read.Value[4]
            .Default.Should()
            .BeEquivalentTo(new Dictionary<string, object?> { ["fadeIn"] = 500d });
    }

    [Fact]
    public async Task A_field_call_adds_the_label_section_limits_choices_and_picker()
    {
        Result<IReadOnlyList<WidgetSettingsField>> read = await ReadAsync(
            """
            {
              speed: field.number(5, { label: 'Scroll speed', help: 'Higher is faster.', section: 'Look', min: 1, max: 10, step: 0.5 }),
              accent: field.color('#ff0066'),
              mode: field.select('dark', { dark: 'Dark', light: 'Light' }, { label: 'Mode' }),
              events: field.multiselect(['sub'], { sub: 'Subs', raid: 'Raids' }),
              reward: field.pick('reward', { label: 'Reward' }),
            }
            """
        );

        read.IsSuccess.Should().BeTrue(read.ErrorMessage);
        WidgetSettingsField speed = read.Value[0];
        (speed.Label.Text, speed.Help!.Text, speed.Group.Text)
            .Should()
            .Be(("Scroll speed", "Higher is faster.", "Look"));
        (speed.Default, speed.Min, speed.Max, speed.Step).Should().Be((5d, 1d, 10d, 0.5d));
        (read.Value[1].Type, read.Value[1].Default).Should().Be(("color", "#ff0066"));
        read.Value[2]
            .Options!.Select(o => (o.Value, o.Label.Text))
            .Should()
            .Equal(("dark", "Dark"), ("light", "Light"));
        read.Value[3].Default.Should().BeEquivalentTo(new[] { "sub" });
        (read.Value[4].Type, read.Value[4].Picker, read.Value[4].Default)
            .Should()
            .Be(("text", "reward", ""));
    }

    [Fact]
    public async Task A_setting_written_like_a_Vue_prop_gives_the_same_form_as_a_field_call()
    {
        Result<IReadOnlyList<WidgetSettingsField>> props = await ReadAsync(
            """
            {
              delay: { default: -1, label: 'Wait', help: 'In seconds.', section: 'Time', min: -5, max: 60, step: 0.5 },
              loud: { default: true, showWhen: { mode: 'dark' } },
              title: { default: 'Hi' },
              accent: { default: '#ff0066', type: 'color' },
              mode: { default: 'dark', options: { dark: 'Night', light: 'Day' } },
              style: { options: ['softWave', 'rain'], default: 'rain' },
              events: { default: ['sub'], options: ['sub', 'raid'] },
              words: { default: [] },
              reward: { default: '', pick: 'reward' },
              timings: { default: { fadeIn: 500 }, label: 'Times' },
            }
            """
        );
        Result<IReadOnlyList<WidgetSettingsField>> calls = await ReadAsync(
            """
            {
              delay: field.number(-1, { label: 'Wait', help: 'In seconds.', section: 'Time', min: -5, max: 60, step: 0.5 }),
              loud: field.toggle(true, { showWhen: { mode: 'dark' } }),
              title: field.text('Hi'),
              accent: field.color('#ff0066'),
              mode: field.select('dark', { dark: 'Night', light: 'Day' }),
              style: field.select('rain', ['softWave', 'rain']),
              events: field.multiselect(['sub'], ['sub', 'raid']),
              words: field.list([]),
              reward: field.pick('reward'),
              timings: field.group({ fadeIn: 500 }, { label: 'Times' }),
            }
            """
        );

        props.IsSuccess.Should().BeTrue(props.ErrorMessage);
        props.Value.Should().BeEquivalentTo(calls.Value, o => o.WithStrictOrdering());
        props
            .Value.Select(f => f.Type)
            .Should()
            .Equal(
                "number",
                "bool",
                "text",
                "color",
                "select",
                "select",
                "multiselect",
                "list",
                "text",
                "group"
            );
    }

    [Theory]
    [InlineData("{ marginTop: field.number(null, { min: 0 }) }")]
    [InlineData("{ marginTop: { default: null, type: 'number', min: 0 } }")]
    public async Task A_number_can_start_empty(string form)
    {
        Result<IReadOnlyList<WidgetSettingsField>> read = await ReadAsync(form);

        read.IsSuccess.Should().BeTrue(read.ErrorMessage);
        WidgetSettingsField field = read.Value.Single();
        (field.Type, field.Default, field.Min).Should().Be(("number", null, 0d));
    }

    [Fact]
    public async Task A_group_may_hold_a_value_named_default_deeper_down()
    {
        Result<IReadOnlyList<WidgetSettingsField>> read = await ReadAsync(
            "{ colors: { title: { default: 'red', hover: 'blue' } } }"
        );

        read.IsSuccess.Should().BeTrue(read.ErrorMessage);
        read.Value.Single().Type.Should().Be("group");
    }

    [Theory]
    [InlineData("{\n  size: {\n    default: 5,\n    mim: 1,\n  },\n}", 5, "mim")]
    [InlineData("{\n  size: {\n    default: 'x',\n    type: 'colour',\n  },\n}", 5, "color")]
    [InlineData("{\n  size: {\n    default: 'a',\n    options: 5,\n  },\n}", 5, "choices")]
    [InlineData("{\n  size: {\n    default: null,\n  },\n}", 4, "type: 'number'")]
    [InlineData("{\n  size: {\n    default: start,\n  },\n}", 4, "start")]
    [InlineData("{\n  ok: true,\n  size: start,\n}", 4, "start")]
    [InlineData("{\n  size: field.nummer(5),\n}", 3, "nummer")]
    [InlineData("{\n  size: field.number(),\n}", 3, "number")]
    [InlineData("{\n  size: load(5),\n}", 3, "field.")]
    [InlineData("{\n  size: NomNomz.field.number(5),\n}", 3, "field.")]
    public async Task A_value_the_bot_cannot_read_names_its_line(string form, int line, string word)
    {
        Result<IReadOnlyList<WidgetSettingsField>> read = await ReadAsync(form);

        read.IsFailure.Should().BeTrue();
        ProjectBuildError error = ((ProjectBuildFailure)read.ErrorData!).Errors.Single();
        error.Line.Should().Be(line);
        error.Message.Should().Contain(word);
    }

    [Fact]
    public async Task A_default_that_is_not_a_choice_is_refused()
    {
        Result<IReadOnlyList<WidgetSettingsField>> read = await ReadAsync(
            "{ mode: field.select('blue', { dark: 'Dark' }) }"
        );

        read.IsFailure.Should().BeTrue();
        read.ErrorMessage.Should().Contain("mode").And.Contain("options");
    }
}
