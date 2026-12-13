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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// The one check an overlay-only action makes before it sends an event: the channel installed the widget, it is on,
/// and a browser source has it open. Each caller turns the outcome into its own reply.
/// </summary>
public sealed class OverlayWidgetCheckTests
{
    private const string Key = "made_up_widget";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c171");
    private static readonly Guid WidgetId = Guid.Parse("0192a000-0000-7000-8000-00000000c172");

    private static WidgetDetail Widget(bool enabled, bool attached) =>
        new(
            WidgetId,
            "Made up widget",
            null,
            "vue",
            "",
            enabled,
            null,
            null,
            null,
            [],
            [],
            null,
            null,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch,
            false,
            attached,
            false
        );

    private static IWidgetService Widgets(Result<WidgetDetail> found)
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .FindInstalledAsync(Channel.ToString(), Key, Arg.Any<CancellationToken>())
            .Returns(found);
        return widgets;
    }

    [Fact]
    public async Task An_enabled_widget_with_an_open_browser_source_is_open_and_carries_the_widget()
    {
        IWidgetService widgets = Widgets(Result.Success(Widget(enabled: true, attached: true)));

        OverlayWidgetCheck check = await widgets.CheckOverlayAsync(Channel, Key, default);

        check.Status.Should().Be(OverlayWidgetStatus.Open);
        check.Widget.Should().NotBeNull();
        check.Widget!.Id.Should().Be(WidgetId);
    }

    [Fact]
    public async Task A_widget_nobody_has_open_is_not_attached_but_still_carries_the_widget()
    {
        IWidgetService widgets = Widgets(Result.Success(Widget(enabled: true, attached: false)));

        OverlayWidgetCheck check = await widgets.CheckOverlayAsync(Channel, Key, default);

        check.Status.Should().Be(OverlayWidgetStatus.NotAttached);
        check.Widget!.Id.Should().Be(WidgetId);
    }

    [Fact]
    public async Task A_disabled_widget_is_disabled_even_when_a_browser_source_has_it_open()
    {
        IWidgetService widgets = Widgets(Result.Success(Widget(enabled: false, attached: true)));

        OverlayWidgetCheck check = await widgets.CheckOverlayAsync(Channel, Key, default);

        check.Status.Should().Be(OverlayWidgetStatus.Disabled);
        check.Widget!.Id.Should().Be(WidgetId);
    }

    [Fact]
    public async Task A_widget_the_channel_never_installed_is_not_installed_and_carries_no_widget()
    {
        IWidgetService widgets = Widgets(Result.Failure<WidgetDetail>("none", "WIDGET_NOT_FOUND"));

        OverlayWidgetCheck check = await widgets.CheckOverlayAsync(Channel, Key, default);

        check.Status.Should().Be(OverlayWidgetStatus.NotInstalled);
        check.Widget.Should().BeNull();
    }
}
