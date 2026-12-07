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
using Jint;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The editor preview runs a widget against <c>Assets/editor/preview-sdk.js</c> instead of the live overlay SDK.
/// A widget that works in the preview must work on stream, so the preview SDK has the live surface, and what
/// the widget does that would reach the bot is shown to the author instead of vanishing.
/// </summary>
public sealed class EditorPreviewSdkTests
{
    private const string Window = """
        var window = this;
        var __listeners = {};
        window.addEventListener = function (type, fn) { (__listeners[type] = __listeners[type] || []).push(fn); };
        var __told = [];
        window.parent = { postMessage: function (m) { __told.push(m.__nnzPreview); } };
        function __post(data) { (__listeners.message || []).forEach(function (fn) { fn({ data: data }); }); }
        window.WIDGET_SETTINGS = { color: "red" };
        """;

    private static Engine Preview() => PreviewSdkRuntime.Load(Window);

    private static string Text(Engine engine, string script) => engine.Evaluate(script).ToString();

    [Fact]
    public void The_preview_sdk_has_exactly_the_live_sdk_surface()
    {
        OverlaySdkRuntime live = OverlaySdkRuntime.Connected();
        Engine preview = Preview();
        const string surface =
            "Object.keys(window.NomNomz).sort().join(',') + '|' + ['actions', 'data', 'spotify', 'widget']"
            + ".map(function (k) { return k + ':' + Object.keys(window.NomNomz[k]).sort().join(','); }).join('|')";

        Text(preview, surface).Should().Be(live.Text(surface));
    }

    [Fact]
    public void A_data_read_in_the_preview_answers_a_sample_and_is_shown_to_the_author_and_never_fetches()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            var fetch = function () { throw new Error("the preview must not touch the network"); };
            var track = null; var queue = null; var stored = "unset"; var spotify = null;
            NomNomz.data.nowPlaying().then(function (d) { track = d.track; });
            NomNomz.data.queue().then(function (q) { queue = q.length; });
            NomNomz.data.storage("holder").then(function (v) { stored = v; });
            NomNomz.spotify.playbackToken().then(function (r) { spotify = r.error; });
            """
        );

        Text(preview, "track").Should().Be("Preview Track");
        Text(preview, "queue").Should().Be("0");
        Text(preview, "stored === null").Should().Be("true");
        Text(preview, "spotify").Should().Be("error");
        Text(
                preview,
                "__told.filter(function (t) { return t.kind === 'data'; }).map(function (t) { return t.what + (t.key ? ' ' + t.key : ''); }).join('|')"
            )
            .Should()
            .Be("nowPlaying|queue|storage holder|spotify.playbackToken");
    }

    [Fact]
    public void Stream_stats_in_the_preview_answer_the_sample_stream_with_only_the_metrics_asked_for()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            window.WIDGET_PREVIEW_STATS = {
              stream: { id: "test-stream", startedAt: "2026-10-20T10:00:00Z", game: "Sample game" },
              followers: 3,
              chat: { messages: 480, uniqueChatters: 31 },
              commandsRun: { total: 55, top: [] },
            };
            var stats = null;
            NomNomz.data.streamStats({ metrics: ["followers", "chat"] }).then(function (s) { stats = s; });
            """
        );

        Text(preview, "stats.stream.game").Should().Be("Sample game");
        Text(preview, "stats.followers").Should().Be("3");
        Text(preview, "stats.chat.uniqueChatters").Should().Be("31");
        Text(preview, "'commandsRun' in stats").Should().Be("false");
        Text(
                preview,
                "__told.filter(function (t) { return t.what === 'streamStats'; }).map(function (t) { return t.key; }).join('|')"
            )
            .Should()
            .Be("followers,chat");
    }

    // Stoney 2026-12-06: defineSettings is both the form and the typed values, "basically how vue prop definitions
    // work" — so the object it returns stays current when the dashboard changes a setting, like a prop does.
    [Fact]
    public void The_object_defineSettings_returns_holds_the_new_values_after_the_dashboard_changes_them()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            var settings = NomNomz.defineSettings({ color: field.color("green"), size: 1 });
            var seen = null;
            NomNomz.onSettings(function (s) { seen = s; });
            __post({ __nnzSettings: { color: "blue", size: 3 } });
            """
        );

        Text(preview, "settings.color").Should().Be("blue");
        Text(preview, "String(settings.size)").Should().Be("3");
        Text(preview, "String(seen === settings)").Should().Be("true");
    }

    [Fact]
    public void A_live_overlay_fills_in_a_setting_it_was_not_sent_and_follows_the_dashboard()
    {
        OverlaySdkRuntime live = OverlaySdkRuntime.Connected();
        live.Evaluate(
            "var settings = NomNomz.defineSettings({ speed: field.number(5), loud: true });"
        );
        live.Text("settings.speed + '|' + settings.loud").Should().Be("5|true");

        live.Deliver("WidgetSettingsChanged", new { settings = new { speed = 9 } });

        live.Text("settings.speed + '|' + settings.loud").Should().Be("9|true");
    }

    [Fact]
    public void A_setting_the_dashboard_no_longer_sends_is_gone_from_the_returned_object()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            var settings = NomNomz.defineSettings({ fields: [] });
            __post({ __nnzSettings: { size: 3 } });
            """
        );

        Text(preview, "String('color' in settings)").Should().Be("false");
    }

    [Fact]
    public void A_throwing_handler_is_shown_to_the_author_and_the_other_handlers_still_run()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            var got = null;
            NomNomz.onAny(function () { throw new Error("boom"); });
            NomNomz.on("follow", function (d) { got = d.user; });
            __post({ __nnzFire: { type: "follow", data: { user: "kitte" } } });
            """
        );

        Text(preview, "got").Should().Be("kitte");
        Text(preview, "__told.length").Should().Be("1");
        Text(preview, "__told[0].kind").Should().Be("error");
        Text(preview, "__told[0].message").Should().Be("onAny handler: boom");
    }

    [Fact]
    public void An_action_is_recorded_with_its_parameters_and_never_reaches_a_bot()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            var ok = null;
            NomNomz.actions.invoke("obs_switch_scene", { scene: "BRB" }).then(function (r) { ok = r.success; });
            """
        );

        Text(preview, "ok").Should().Be("true");
        Text(preview, "__told[0].kind").Should().Be("action");
        Text(preview, "__told[0].actionType").Should().Be("obs_switch_scene");
        Text(preview, "__told[0].params.scene").Should().Be("BRB");
    }

    [Fact]
    public void Settings_start_from_the_injected_values_and_follow_editor_changes()
    {
        Engine preview = Preview();
        preview.Execute(
            """
            var seen = [];
            NomNomz.onSettings(function (s) { seen.push(s.color); });
            __post({ __nnzSettings: { color: "blue" } });
            """
        );

        Text(preview, "seen.join(',')").Should().Be("red,blue");
        Text(preview, "NomNomz.settings.color").Should().Be("blue");
    }
}
