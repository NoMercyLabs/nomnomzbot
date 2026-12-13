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
using Jint;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Runs the served overlay SDK in Jint behind a fake browser: a WebSocket that records what the widget sends, a
/// ticket fetch that always succeeds, and no-op timers and DOM. The SDK is connected and hand-shaken, so a test
/// delivers hub messages exactly as the overlay hub frames them and asserts what the widget code receives.
/// </summary>
internal sealed class OverlaySdkRuntime
{
    private const char RecordSeparator = (char)30;

    private const string Browser = """
        var window = this;
        window.addEventListener = function () {};
        var console = { error: function () {}, warn: function () {}, log: function () {} };
        var location = { search: "?token=overlay-token&widgetId=widget-1", protocol: "https:", host: "bot.test", origin: "https://bot.test", reload: function () {} };
        function URLSearchParams(query) {
          var values = {};
          query.replace(/^\?/, "").split("&").forEach(function (pair) {
            if (!pair) return;
            var parts = pair.split("=");
            values[decodeURIComponent(parts[0])] = decodeURIComponent(parts[1] || "");
          });
          this.get = function (key) { return key in values ? values[key] : null; };
        }
        var setInterval = function () { return 0; };
        var setTimeout = function () { return 0; };
        var clearTimeout = function () {};
        var __sockets = [];
        function WebSocket(url) { this.url = url; this.readyState = 1; this.sent = []; __sockets.push(this); }
        WebSocket.OPEN = 1;
        WebSocket.prototype.send = function (data) { this.sent.push(String(data)); };
        WebSocket.prototype.close = function () {};
        var fetch = function () {
          return Promise.resolve({ status: 200, ok: true, json: function () { return Promise.resolve({ ticket: "ticket-1" }); } });
        };
        var __plays = 0;
        var __elements = [];
        function __element() {
          var el = {
            style: {},
            volume: 1,
            playing: false,
            listeners: {},
            addEventListener: function (type, handler) { (el.listeners[type] = el.listeners[type] || []).push(handler); },
            fire: function (type) { (el.listeners[type] || []).slice().forEach(function (h) { h(); }); },
            play: function () { __plays++; el.playing = true; return Promise.resolve(); },
            pause: function () { el.playing = false; }
          };
          __elements.push(el);
          return el;
        }
        var __documentListeners = [];
        var document = {
          addEventListener: function (type, handler, capture) { __documentListeners.push({ type: type, handler: handler, capture: capture }); },
          getElementById: function () { return null; },
          createElement: __element,
          body: { appendChild: function () {} },
          head: { appendChild: function () {} },
          documentElement: { appendChild: function () {} }
        };
        """;

    private static readonly JsonSerializerOptions HubJson = new(JsonSerializerDefaults.Web);

    private readonly Engine _engine;

    private OverlaySdkRuntime(Engine engine) => _engine = engine;

    /// <summary>The SDK loaded, its socket open, and the SignalR handshake answered.</summary>
    public static OverlaySdkRuntime Connected()
    {
        Engine engine = new();
        engine.Execute(Browser);
        engine.Execute(ServedSdk());

        OverlaySdkRuntime runtime = new(engine);
        runtime.Evaluate("__sockets[0].onopen()");
        runtime.Receive("{}");
        return runtime;
    }

    /// <summary>Connected, and the hub accepted the widget's join, so hub calls go out at once.</summary>
    public static OverlaySdkRuntime Joined()
    {
        OverlaySdkRuntime runtime = Connected();
        runtime.Receive("""{"type":3,"invocationId":"join","result":{"success":true}}""");
        return runtime;
    }

    /// <summary>Delivers one hub invocation, framed as the overlay hub sends it.</summary>
    public void Deliver(string target, object argument)
    {
        string message = JsonSerializer.Serialize(
            new
            {
                type = 1,
                target,
                arguments = new[] { argument },
            },
            HubJson
        );
        Receive(message);
    }

    /// <summary>Delivers the hub's completion for one of the page's invocations.</summary>
    public void Complete(string invocationId, object result) =>
        Receive(
            JsonSerializer.Serialize(
                new
                {
                    type = 3,
                    invocationId,
                    result,
                },
                HubJson
            )
        );

    /// <summary>How many audio elements the page has started playing.</summary>
    public int AudioPlays => (int)_engine.Evaluate("__plays").AsNumber();

    /// <summary>Every frame the page sent over its socket.</summary>
    public string SentFrames => _engine.Evaluate("__sockets[0].sent.join('|')").ToString();

    /// <summary>The engine itself, for a test that needs a typed result.</summary>
    public Engine Engine => _engine;

    public void Evaluate(string script) => _engine.Evaluate(script);

    /// <summary>The script's value as text, the way JavaScript prints it.</summary>
    public string Text(string script) => _engine.Evaluate(script).ToString();

    private void Receive(string frame)
    {
        _engine.SetValue("__frame", frame + RecordSeparator);
        _engine.Evaluate("__sockets[0].onmessage({ data: __frame })");
    }

    private static string ServedSdk()
    {
        OverlaySdkController controller = new()
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
        ContentResult result = (ContentResult)controller.Get();
        return result.Content!;
    }
}
