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

using System.Text.RegularExpressions;
using FluentAssertions;
using Jint;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// S2 defect B: the served bridge script runs in Jint against fake sockets. The bridge must open its local OBS
/// socket as soon as the relay hands it the channel settings (not on the first command), identify with the
/// channel's saved event mask, forward events, and redial OBS after it closes.
/// </summary>
public sealed class ObsBridgeScriptBehaviorTests
{
    private const string Prelude = """
        var RS_ = String.fromCharCode(30);
        var __sockets = [];
        var __timers = [];
        function WebSocket(url) { this.url = url; this.readyState = 0; this.sent = []; __sockets.push(this); }
        WebSocket.OPEN = 1;
        WebSocket.prototype.send = function (d) { this.sent.push(String(d)); };
        WebSocket.prototype.close = function () { this.readyState = 3; if (this.onclose) this.onclose({ code: 1006 }); };
        var location = { search: "", hash: "#token=t", protocol: "http:", host: "bot.test" };
        // As in a browser: only a leading "?" goes, a "#" stays part of the first key.
        function URLSearchParams(q) { this.q = String(q || "").replace(/^[?]/, ""); }
        URLSearchParams.prototype.get = function (k) {
          var m = ("&" + this.q).match(new RegExp("&" + k + "=([^&]*)"));
          return m ? decodeURIComponent(m[1]) : null;
        };
        var document = { getElementById: function () { return { textContent: "" }; } };
        var console = { log: function () {}, warn: function () {}, error: function () {} };
        function setTimeout(fn, ms) { __timers.push({ fn: fn, ms: ms }); return __timers.length; }
        function setInterval() { return 0; }
        var localStorage = { getItem: function () { return null; }, setItem: function () {}, removeItem: function () {} };
        function __open(s) { s.readyState = 1; if (s.onopen) s.onopen(); }
        function __relayPush(obj) { __sockets[0].onmessage({ data: JSON.stringify(obj) + RS_ }); }
        function __obsFrame(s, obj) { s.onmessage({ data: JSON.stringify(obj) }); }
        function __obsSockets() { return __sockets.filter(function (s) { return s.url.indexOf("ws://127.0.0.1:") === 0; }); }
        function __runTimers() { var t = __timers; __timers = []; t.forEach(function (x) { x.fn(); }); }
        """;

    private static Engine LoadBridge(string search, string hash)
    {
        ContentResult page = (ContentResult)new ObsBridgeHostController().Get();
        string script = Regex
            .Match(page.Content!, "<script nonce=\"[^\"]+\">(?<js>[\\s\\S]*?)</script>")
            .Groups["js"]
            .Value;
        Engine engine = new();
        engine.Execute(Prelude);
        engine.Execute($"location.search = '{search}'; location.hash = '{hash}';");
        engine.Execute(script);
        return engine;
    }

    private static Engine StartBridgeWithSettings(int port, int mask)
    {
        Engine engine = LoadBridge(search: "", hash: "#token=t");
        engine.Execute(
            "__open(__sockets[0]); __relayPush({});"
                + $"__relayPush({{ type: 1, target: 'SetObsCredentials', arguments: [null, {port}, {mask}] }});"
        );
        return engine;
    }

    [Fact]
    public void The_bridge_dials_local_obs_on_load_and_identifies_with_the_channel_mask()
    {
        Engine engine = StartBridgeWithSettings(4460, 4 | 64);

        engine
            .Evaluate("__obsSockets().map(function (s) { return s.url; }).join(',')")
            .AsString()
            .Should()
            .Be("ws://127.0.0.1:4460", "the OBS leg opens before any command arrives");

        engine.Execute(
            "var o = __obsSockets()[0]; __open(o); __obsFrame(o, { op: 0, d: { rpcVersion: 1 } });"
        );
        engine
            .Evaluate("JSON.parse(__obsSockets()[0].sent[0]).d.eventSubscriptions")
            .AsNumber()
            .Should()
            .Be(4 | 64, "Identify subscribes with the channel's saved event mask");
    }

    [Fact]
    public void An_obs_event_is_forwarded_to_the_relay_without_any_command()
    {
        Engine engine = StartBridgeWithSettings(4455, 0xFFF);
        engine.Execute(
            "var o = __obsSockets()[0]; __open(o); __obsFrame(o, { op: 0, d: { rpcVersion: 1 } });"
                + "__obsFrame(o, { op: 2, d: { negotiatedRpcVersion: 1 } });"
                + "__obsFrame(o, { op: 5, d: { eventType: 'CurrentProgramSceneChanged', eventData: { sceneName: 'Game' } } });"
        );

        engine
            .Evaluate(
                "__sockets[0].sent.filter(function (f) { return f.indexOf('ForwardObsEvent') >= 0; }).length"
            )
            .AsNumber()
            .Should()
            .Be(1);
    }

    [Fact]
    public void The_bridge_redials_obs_after_the_obs_socket_closes()
    {
        Engine engine = StartBridgeWithSettings(4455, 0xFFF);
        engine.Execute(
            "var o = __obsSockets()[0]; __open(o); __obsFrame(o, { op: 0, d: { rpcVersion: 1 } });"
                + "__obsFrame(o, { op: 2, d: { negotiatedRpcVersion: 1 } }); o.close(); __runTimers();"
        );

        engine
            .Evaluate("__obsSockets().length")
            .AsNumber()
            .Should()
            .Be(2, "a closed OBS socket is redialed so events keep flowing after OBS restarts");
    }

    [Fact]
    public void The_bridge_tells_the_relay_when_obs_opens_after_the_page()
    {
        const string readyCalls =
            "__sockets[0].sent.filter(function (f) { return f.indexOf('\"ObsReady\"') >= 0; }).length";
        Engine engine = StartBridgeWithSettings(4455, 0xFFF);
        engine.Execute("__obsSockets()[0].close(); __runTimers();");
        engine
            .Evaluate(readyCalls)
            .AsNumber()
            .Should()
            .Be(0, "OBS is still closed after the first dial");

        engine.Execute(
            "var o = __obsSockets()[1]; __open(o); __obsFrame(o, { op: 0, d: { rpcVersion: 1 } });"
                + "__obsFrame(o, { op: 2, d: { negotiatedRpcVersion: 1 } });"
        );

        engine
            .Evaluate(readyCalls)
            .AsNumber()
            .Should()
            .Be(1, "the dashboard can only open its OBS buttons when it hears that OBS answers");
    }

    [Fact]
    public void A_vts_command_that_finds_no_vtube_studio_answers_that_the_link_is_down()
    {
        Engine engine = StartBridgeWithSettings(4455, 0xFFF);
        engine.Execute(
            """
            var command = JSON.stringify({ kind: "vts_request", requestType: "APIStateRequest" });
            __relayPush({ type: 1, target: "ExecuteObsRequest", arguments: ["c1", command] });
            __sockets.filter(function (s) { return s.url === "ws://localhost:8001"; })[0].close();
            var acks = __sockets[0].sent.filter(function (f) { return f.indexOf('"AckCommand"') >= 0; });
            """
        );

        engine
            .Evaluate("JSON.parse(JSON.parse(acks[0].slice(0, -1)).arguments[2]).linkDown")
            .AsBoolean()
            .Should()
            .BeTrue();
    }

    [Fact]
    public void The_bridge_subscribes_the_chosen_vts_events_and_forwards_them()
    {
        Engine engine = StartBridgeWithSettings(4455, 0xFFF);
        engine.Execute(
            """
            function command(id, events) {
              var payload = JSON.stringify({ kind: "vts_request", requestType: "APIStateRequest", events: events });
              __relayPush({ type: 1, target: "ExecuteObsRequest", arguments: [id, payload] });
            }
            command("c1", ["ModelLoadedEvent", "HotkeyTriggeredEvent"]);
            var v = __sockets.filter(function (s) { return s.url === "ws://localhost:8001"; })[0];
            __open(v);
            __obsFrame(v, { requestID: "vts-token", data: { authenticationToken: "plugin-1" } });
            __obsFrame(v, { requestID: "vts-auth", data: { authenticated: true } });
            command("c2", ["HotkeyTriggeredEvent"]);
            __obsFrame(v, { messageType: "HotkeyTriggeredEvent", data: { hotkeyName: "Wave" } });
            var subscriptions = v.sent.map(function (f) { return JSON.parse(f); })
              .filter(function (f) { return f.messageType === "EventSubscriptionRequest"; })
              .map(function (f) { return f.data.eventName + ":" + f.data.subscribe; });
            """
        );

        engine
            .Evaluate("subscriptions.join(',')")
            .AsString()
            .Should()
            .Be(
                "ModelLoadedEvent:true,HotkeyTriggeredEvent:true,ModelLoadedEvent:false",
                "the page subscribes what the channel chose and drops what it switched off"
            );
        engine
            .Evaluate(
                "__sockets[0].sent.filter(function (f) { return f.indexOf('ForwardVtsEvent') >= 0; }).length"
            )
            .AsNumber()
            .Should()
            .Be(1);
    }

    [Fact]
    public void The_new_address_keeps_the_token_out_of_every_url_and_sends_it_as_the_first_message()
    {
        Engine engine = LoadBridge(search: "", hash: "#token=secret-1");
        engine.Execute("__open(__sockets[0]); __relayPush({});");

        engine.Evaluate("__sockets[0].url").AsString().Should().Be("ws://bot.test/hubs/obs");
        engine
            .Evaluate("__sockets[0].sent[1]")
            .AsString()
            .Should()
            .Be(
                """{"type":1,"target":"Authenticate","arguments":["secret-1"]}""" + "\u001e",
                "the hub registers the bridge only after this message"
            );
    }

    [Fact]
    public void The_old_address_still_connects_by_the_query_form_and_sends_no_extra_message()
    {
        Engine engine = LoadBridge(search: "?token=old-1", hash: "");
        engine.Execute("__open(__sockets[0]); __relayPush({});");

        engine
            .Evaluate("__sockets[0].url")
            .AsString()
            .Should()
            .Be(
                "ws://bot.test/hubs/obs?token=old-1",
                "the hub decides whether the old form is still allowed"
            );
        engine.Evaluate("__sockets[0].sent.length").AsNumber().Should().Be(1, "only the handshake");
    }
}
