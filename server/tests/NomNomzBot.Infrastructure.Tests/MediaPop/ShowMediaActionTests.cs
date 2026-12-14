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
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.MediaPop;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaPop;

/// <summary>
/// Behavior of the <c>show_media</c> pipeline action: it pushes exactly one <c>media_pop_show</c> event to the
/// channel's Media Pop widget with the file the source rules resolved and the place the step named, and it fails
/// closed (a typed failure, zero pushes) when the source is refused or the widget is off or not open.
/// </summary>
public sealed class ShowMediaActionTests
{
    private const string Mp4 = "https://static2.klipy.com/ii/h/52/0b/clip.mp4";
    private static readonly Guid Broadcaster = Guid.Parse("0192c000-0000-7000-8000-0000000000c1");
    private static readonly Guid WidgetId = Guid.Parse("0192c000-0000-7000-8000-0000000000aa");

    private readonly IWidgetService _widgets = Substitute.For<IWidgetService>();
    private readonly IWidgetEventNotifier _overlay = Substitute.For<IWidgetEventNotifier>();
    private readonly IMediaPopSourceService _sources = Substitute.For<IMediaPopSourceService>();
    private readonly List<(Guid WidgetId, string EventType, object? Data)> _pushes = [];

    public ShowMediaActionTests()
    {
        _overlay
            .SendWidgetEventAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                _pushes.Add((call.ArgAt<Guid>(1), call.ArgAt<string>(2), call.ArgAt<object?>(3)));
                return Task.CompletedTask;
            });
        _sources
            .ResolveAsync(Broadcaster, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Success(new MediaPopSource(call.ArgAt<string>(1), "video")));
    }

    private ShowMediaAction Action() => new(_widgets, _overlay, _sources);

    // Stoney, 2026-12-14: the box is one preview, the rarely touched settings are folded, and an empty box says
    // what it means. The dashboard draws the form from exactly this description.
    [Fact]
    public void The_step_form_places_the_box_folds_the_extras_and_says_what_empty_means()
    {
        IReadOnlyList<PipelineActionFieldDescriptor> fields = Action().Fields;

        fields
            .Where(f => f.Group == PipelineFieldGroups.Placement)
            .Select(f => f.Name)
            .Should()
            .Equal("x", "y", "width", "height");
        fields
            .Where(f => f.Group == PipelineFieldGroups.More)
            .Select(f => f.Name)
            .Should()
            .Equal("fit", "animation", "duration_ms", "volume");
        fields.Where(f => f.Group is not null).Should().OnlyContain(f => f.Placeholder != null);
    }

    private static PipelineExecutionContext Ctx() =>
        new()
        {
            BroadcasterId = Broadcaster,
            TriggeredByUserId = "user",
            TriggeredByDisplayName = "User",
            MessageId = "msg",
            RawMessage = "",
        };

    private static ActionDefinition Def(string json) =>
        JsonSerializer.Deserialize<ActionDefinition>(json)!;

    private static WidgetDetail Widget(bool enabled, bool attached) =>
        new(
            WidgetId,
            "Media Pop",
            null,
            "vue",
            "<template/>",
            enabled,
            null,
            null,
            null,
            new(),
            [],
            null,
            null,
            DateTime.UtcNow,
            DateTime.UtcNow,
            false,
            attached,
            false
        );

    private void WidgetIs(bool enabled = true, bool attached = true) =>
        _widgets
            .FindInstalledAsync(Broadcaster.ToString(), "media_pop", Arg.Any<CancellationToken>())
            .Returns(Result.Success(Widget(enabled, attached)));

    private MediaPopPayload OnlyPush()
    {
        _pushes.Should().ContainSingle();
        _pushes[0].WidgetId.Should().Be(WidgetId);
        _pushes[0].EventType.Should().Be("media_pop_show");
        return _pushes[0].Data.Should().BeOfType<MediaPopPayload>().Subject;
    }

    [Fact]
    public async Task A_step_pushes_one_pop_with_the_resolved_file_and_the_place_it_names()
    {
        WidgetIs();

        ActionResult result = await Action()
            .ExecuteAsync(
                Ctx(),
                Def(
                    $$"""{"type":"show_media","urls":["{{Mp4}}"],"x":100,"y":50,"width":640,"height":360,"fit":"cover","animation":"slide_up","duration_ms":8000,"volume":40}"""
                )
            );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        OnlyPush()
            .Should()
            .Be(
                new MediaPopPayload(Mp4, "video", 8000, 100, 50, 640, 360, "cover", "slide_up", 40)
            );
    }

    [Fact]
    public async Task A_step_without_place_or_look_leaves_those_to_the_widget_settings()
    {
        WidgetIs();

        ActionResult result = await Action()
            .ExecuteAsync(Ctx(), Def($$"""{"type":"show_media","urls":["{{Mp4}}"]}"""));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        OnlyPush()
            .Should()
            .Be(new MediaPopPayload(Mp4, "video", 5000, null, null, null, null, null, null, 0));
    }

    [Fact]
    public async Task Place_size_duration_and_volume_are_clamped_and_an_unknown_look_is_dropped()
    {
        WidgetIs();

        ActionResult result = await Action()
            .ExecuteAsync(
                Ctx(),
                Def(
                    $$"""{"type":"show_media","urls":["{{Mp4}}"],"x":-40,"y":99999,"width":2,"height":99999,"fit":"zoom","animation":"spin","duration_ms":999999,"volume":500}"""
                )
            );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        OnlyPush()
            .Should()
            .Be(new MediaPopPayload(Mp4, "video", 60000, 0, 7680, 16, 7680, null, null, 100));
    }

    [Fact]
    public async Task With_several_sources_the_pop_shows_one_of_them_and_over_many_runs_each_one_comes_up()
    {
        WidgetIs();
        string[] links = [Mp4, "https://static2.klipy.com/ii/h/52/0b/other.mp4"];
        string json = $$"""{"type":"show_media","urls":["{{links[0]}}","{{links[1]}}"]}""";

        for (int run = 0; run < 60; run++)
            await Action().ExecuteAsync(Ctx(), Def(json));

        List<string> shown = [.. _pushes.Select(p => ((MediaPopPayload)p.Data!).Url).Distinct()];
        shown.Should().BeEquivalentTo(links);
    }

    [Fact]
    public async Task An_uploaded_asset_and_the_links_share_one_pool()
    {
        WidgetIs();
        string asset = Guid.CreateVersion7().ToString();

        for (int run = 0; run < 60; run++)
            await Action()
                .ExecuteAsync(
                    Ctx(),
                    Def($$"""{"type":"show_media","asset":"{{asset}}","urls":["{{Mp4}}"]}""")
                );

        _pushes
            .Select(p => ((MediaPopPayload)p.Data!).Url)
            .Distinct()
            .Should()
            .BeEquivalentTo([asset, Mp4]);
    }

    [Fact]
    public async Task A_step_with_no_source_fails_and_pushes_nothing()
    {
        WidgetIs();

        ActionResult result = await Action().ExecuteAsync(Ctx(), Def("""{"type":"show_media"}"""));

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("MEDIA_POP_NO_SOURCE");
        _pushes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_refused_source_fails_with_its_code_and_pushes_nothing()
    {
        WidgetIs();
        _sources
            .ResolveAsync(Broadcaster, "https://evil.example/a.gif", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<MediaPopSource>("refused", "MEDIA_POP_LINK_REFUSED"));

        ActionResult result = await Action()
            .ExecuteAsync(
                Ctx(),
                Def("""{"type":"show_media","urls":["https://evil.example/a.gif"]}""")
            );

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be("MEDIA_POP_LINK_REFUSED");
        _pushes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_widget_that_is_off_or_not_open_fails_closed_with_zero_pushes()
    {
        WidgetIs(enabled: false);
        ActionResult off = await Action()
            .ExecuteAsync(Ctx(), Def($$"""{"type":"show_media","urls":["{{Mp4}}"]}"""));

        WidgetIs(attached: false);
        ActionResult closed = await Action()
            .ExecuteAsync(Ctx(), Def($$"""{"type":"show_media","urls":["{{Mp4}}"]}"""));

        off.Succeeded.Should().BeFalse();
        closed.Succeeded.Should().BeFalse();
        closed.ErrorMessage.Should().Contain("browser source");
        _pushes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_channel_without_the_widget_gets_it_the_first_time_a_step_needs_it()
    {
        _widgets
            .FindInstalledAsync(Broadcaster.ToString(), "media_pop", Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<WidgetDetail>("none", "NOT_FOUND"),
                Result.Success(Widget(enabled: true, attached: true))
            );
        _widgets
            .EnsureSystemWidgetAsync(
                Broadcaster.ToString(),
                "media_pop",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Widget(enabled: true, attached: false)));

        ActionResult result = await Action()
            .ExecuteAsync(Ctx(), Def($$"""{"type":"show_media","urls":["{{Mp4}}"]}"""));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _widgets
            .Received(1)
            .EnsureSystemWidgetAsync(
                Broadcaster.ToString(),
                "media_pop",
                Arg.Any<CancellationToken>()
            );
        OnlyPush();
    }
}
