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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// A streamer who resizes an overlay's browser source in OBS changes the widget's own width setting, once. A
/// resize the bot made itself, another event, or an overlay without a typed width changes nothing.
/// </summary>
public sealed class ObsWidgetSourceResizeListenerTests
{
    private static readonly Guid ChannelId = Guid.Parse("0199c000-0000-7000-8000-0000000000a1");
    private static readonly Guid WidgetId = Guid.Parse("0199c000-0000-7000-8000-0000000000b1");

    private readonly IObsControlService _obs = Substitute.For<IObsControlService>();
    private readonly IWidgetService _widgets = Substitute.For<IWidgetService>();
    private readonly FakeTimeProvider _clock = new();
    private readonly ObsWidgetWork _work;
    private readonly ObsWidgetSourceResizeListener _listener;

    public ObsWidgetSourceResizeListenerTests()
    {
        _work = new(
            _clock,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<ObsWidgetWork>.Instance
        );
        _listener = new(_obs, _widgets, _work);
        _obs.GetBrowserSourcesAsync(ChannelId, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ObsBrowserSourceDto>>([
                    new(
                        "Ticker",
                        $"https://nomnomz.bot/overlay?widgetId={WidgetId}&token=x",
                        true,
                        true
                    ),
                ])
            );
        _widgets
            .UpdateAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<UpdateWidgetRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ => Result.Success(DetailWith(new())));
    }

    private void Widget(string key, Dictionary<string, object?> settings)
    {
        _widgets
            .GetSettingsSchemaAsync(
                ChannelId.ToString(),
                WidgetId.ToString(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new WidgetSettingsSchema(key, key, [], [])));
        _widgets
            .GetAsync(ChannelId.ToString(), WidgetId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(DetailWith(settings)));
    }

    private static WidgetDetail DetailWith(Dictionary<string, object?> settings) =>
        new(
            WidgetId,
            "Event Ticker",
            null,
            "vue",
            "first_party",
            true,
            null,
            null,
            null,
            settings,
            [],
            null,
            null,
            DateTime.UtcNow,
            DateTime.UtcNow,
            false,
            false,
            false
        );

    private static ObsEventReceivedEvent Resize(string type, string json) =>
        new()
        {
            BroadcasterId = ChannelId,
            ObsEventType = type,
            DataJson = json,
        };

    private static UpdateWidgetRequest SavedRequest(IWidgetService widgets) =>
        (UpdateWidgetRequest)
            widgets
                .ReceivedCalls()
                .Single(c => c.GetMethodInfo().Name == nameof(IWidgetService.UpdateAsync))
                .GetArguments()[2]!;

    [Fact]
    public async Task A_resize_in_obs_saves_the_new_width_and_keeps_the_other_settings()
    {
        Widget(
            "event_ticker",
            new()
            {
                ["fullWidth"] = false,
                ["width"] = 1300,
                ["edgeOffset"] = 32,
                ["theme"] = "dark",
            }
        );

        await _listener.HandleAsync(
            Resize(
                "InputSettingsChanged",
                """{"inputName":"Ticker","inputSettings":{"width":1932}}"""
            )
        );

        Dictionary<string, object?> saved = SavedRequest(_widgets).Settings!;
        saved["width"].Should().Be(1868);
        saved["theme"].Should().Be("dark");
        saved["fullWidth"].Should().Be(false);
    }

    // The streamer saved 1300 right after a save that made the bot set 1932: the late report must not undo it.
    [Fact]
    public async Task A_late_report_of_the_bots_own_resize_does_not_undo_a_newer_save()
    {
        ObsEventReceivedEvent report = Resize(
            "InputSettingsChanged",
            """{"inputName":"Ticker","inputSettings":{"width":1932}}"""
        );
        Widget("event_ticker", new() { ["fullWidth"] = false, ["width"] = 1300 });
        _work.NoteOwnWidth(ChannelId, "Ticker", 1932);

        await _listener.HandleAsync(report);
        await _widgets.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default!);

        // Much later the same width is the streamer's own resize.
        _clock.Advance(ObsWidgetWork.OwnWidthWindow + TimeSpan.FromSeconds(1));
        await _listener.HandleAsync(report);
        SavedRequest(_widgets).Settings!["width"].Should().NotBe(1300);
    }

    [Fact]
    public async Task A_source_already_at_the_computed_width_is_not_written_back()
    {
        Widget(
            "event_ticker",
            new()
            {
                ["fullWidth"] = false,
                ["width"] = 1868,
                ["edgeOffset"] = 32,
            }
        );

        await _listener.HandleAsync(
            Resize(
                "InputSettingsChanged",
                """{"inputName":"Ticker","inputSettings":{"width":1932}}"""
            )
        );

        await _widgets.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default!);
    }

    [Theory]
    [InlineData("InputVolumeChanged", """{"inputName":"Ticker","inputSettings":{"width":900}}""")]
    [InlineData("InputSettingsChanged", """{"inputName":"Ticker","inputSettings":{"fps":30}}""")]
    [InlineData("InputSettingsChanged", """{"inputName":"Other","inputSettings":{"width":900}}""")]
    [InlineData("InputSettingsChanged", "not json")]
    public async Task Other_events_and_other_inputs_change_nothing(string type, string json)
    {
        Widget("event_ticker", new() { ["fullWidth"] = false, ["width"] = 1300 });

        await _listener.HandleAsync(Resize(type, json));

        await _widgets.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default!);
    }

    [Fact]
    public async Task A_full_width_ticker_keeps_its_settings_when_the_source_is_resized()
    {
        Widget("event_ticker", new() { ["fullWidth"] = true });

        await _listener.HandleAsync(
            Resize(
                "InputSettingsChanged",
                """{"inputName":"Ticker","inputSettings":{"width":900}}"""
            )
        );

        await _widgets.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default!, default!);
    }
}
