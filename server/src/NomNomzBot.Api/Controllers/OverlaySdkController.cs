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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace NomNomzBot.Api.Controllers;

/// <summary>
/// Serves the overlay SDK (<c>/overlay/sdk.js</c>) — the global (<c>window.NomNomz</c>) every widget builds on.
/// A widget is a real standalone SPA (its own page, not an iframe), so the SDK owns the widget's OWN SignalR
/// connection to the overlay hub: it reads the server-injected config (<c>window.WIDGET_SETTINGS</c>), joins its
/// widget group, and dispatches the channel's subscription-matched events + live settings changes to the widget.
/// The public surface is unchanged from the postMessage era (<c>on</c>/<c>off</c>/<c>onAny</c>/<c>onSettings</c>/
/// <c>settings</c>/<c>reportError</c>) so widget code ports without edits — only the transport changed. On top of
/// it, <c>actions.invoke</c> runs a pipeline action as the channel owner (widget-sdk.md §8). Served anonymously;
/// the token that gates the hub rides in on the page URL, never in this script.
/// </summary>
[ApiController]
[Route("overlay")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting(RateLimiting.RateLimitPolicyNames.Anonymous)]
public sealed class OverlaySdkController : ControllerBase
{
    /// <summary>Stands in for the SDK's version in the script text; swapped for the content hash when served.</summary>
    private const string VersionPlaceholder = "__SDK_VERSION__";

    private const string Sdk = """
        /* NomNomzBot Overlay SDK — window.NomNomz. The widget is a standalone SPA; this SDK opens the widget's own
           SignalR connection to /hubs/overlay, reads the server-injected window.WIDGET_SETTINGS, joins its widget
           group, and delivers the subscription-matched WidgetEvent feed + live WidgetSettingsChanged to the widget.
           API: on / off / onAny / onSettings / settings / reportError (unchanged from the postMessage era), plus
           actions.invoke(actionType, params?, variables?) -> Promise<{ success, output, error, errorCode, variables }>,
           which runs one pipeline action as the channel owner. It rejects only when the socket is not connected.
           The SDK also tells the bot which event types the page registered (every on(type), "*" for onAny), so the
           bot routes exactly those to the widget.
           actions.claim(key) -> Promise<boolean> is true only for the first open copy of the widget to claim key.
           reportYouTubePlayerState(videoId, state, positionMs) -> Promise<boolean> tells the bot what a YouTube player
           page plays (state PLAYING, PAUSED or ENDED); true when the bot accepted the report.
           reportMediaSharePlayerState(requestId | null, state, positionSeconds, durationSeconds, volume) -> Promise<boolean>
           tells the bot what the media-share player does (state idle, playing, paused, ended or error); an ended or
           error report moves the queue on. True when the bot accepted the report.
           data.nowPlaying() / data.queue() / data.storage(key) -> Promise: the channel's current snapshots, read
           with the SDK's own token (header X-Overlay-Token); they reject when the request fails.
           data.streamStats({ stream?, metrics }) -> Promise: the stream window plus the requested metric keys.
           template.render(template, values?) -> Promise<string>: the template rendered for this channel with any helper.
           spotify.playbackToken() -> Promise<{ token } | { error: "blocked" | "error" }>, never rejects.
           image(url, cssPx) -> string: the address of url through the overlay image endpoint (a WebP at twice cssPx,
           the width the element is drawn at, for high-DPI output). It returns url unchanged when it is empty, data:,
           blob:, an .svg, not https once resolved against the page origin, or already an optimized address. An
           optimized image that fails to load is retried once from its original source.
           widget.id / widget.name: who this page is. The widget never holds or parses the token. */
        (function () {
          "use strict";
          var RS = String.fromCharCode(30); // SignalR JSON hub-protocol record separator (0x1e)
          var params = new URLSearchParams(location.search);
          var token = window.WIDGET_TOKEN || params.get("token");
          var widgetId = window.WIDGET_ID || params.get("widgetId");

          var handlers = {};         // eventType -> [fn]
          var anyHandlers = [];      // fn(eventType, data)
          var settingsHandlers = []; // fn(settings)
          // Seed settings from the server-injected config so onSettings fires with the real config on first paint,
          // before the hub even connects — a widget renders configured, never with a flash of defaults.
          var currentSettings = (window.WIDGET_SETTINGS && typeof window.WIDGET_SETTINGS === "object")
            ? window.WIDGET_SETTINGS : {};

          var ws = null;
          var backoffMs = 1000;
          var pendingActions = {}; // invocationId -> { resolve, reject }
          var nextActionId = 0;

          function run(fn, a, b, c) { try { fn(a, b, c); } catch (e) { report((e && e.message) || e); } }

          function report(message) {
            console.error("[widget] error:", message);
            try {
              if (widgetId && ws && ws.readyState === WebSocket.OPEN)
                ws.send(JSON.stringify({ type: 1, target: "ReportRuntimeError", arguments: [widgetId, String(message)] }) + RS);
            } catch (_) {}
          }

          // The join is sent as soon as the SDK loads, so a widget may register after the seed arrived: a late
          // handler gets the kept seed frames it would have seen.
          function on(type, fn) {
            if (typeof fn !== "function") return api;
            want(type);
            (handlers[type] = handlers[type] || []).push(fn);
            replaySeed(function (f) { if (f.eventType === type) run(fn, f.data, f.eventType, f.meta); });
            return api;
          }
          function off(type, fn) { var l = handlers[type]; if (l) handlers[type] = l.filter(function (h) { return h !== fn; }); return api; }
          function onAny(fn) {
            if (typeof fn !== "function") return api;
            want("*");
            anyHandlers.push(fn);
            replaySeed(function (f) { run(fn, f.eventType, f.data, f.meta); });
            return api;
          }
          function onSettings(fn) {
            if (typeof fn === "function") { settingsHandlers.push(fn); run(fn, currentSettings); }
            return api;
          }
          // The form itself is read from this call's source at build time; at runtime it only returns the settings.
          function defineSettings() { return currentSettings; }
          // The event types this page registered, sent to the hub as one Subscribe call so it routes exactly those
          // ("*" = onAny). The set only grows inside one page session (off() does not remove), so a late handler is
          // added, never lost. An empty set is never sent: a page that has registered nothing yet must not wipe its
          // stored list.
          var subscribed = {};
          var subscribeReady = false; // true between a successful join and the socket closing
          var subscribePending = false; // a send is already queued; later additions ride along with it
          function want(type) {
            if (typeof type !== "string" || !/^([A-Za-z0-9_.:-]{1,100}|\*)$/.test(type) || subscribed[type]) return;
            subscribed[type] = true;
            if (subscribeReady && !subscribePending) {
              subscribePending = true;
              setTimeout(function () { subscribePending = false; sendSubscribe(); }, 250);
            }
          }
          function sendSubscribe() {
            var types = Object.keys(subscribed);
            if (!types.length || !widgetId || !ws || ws.readyState !== WebSocket.OPEN) return;
            ws.send(JSON.stringify({ type: 1, target: "Subscribe", arguments: [widgetId, types] }) + RS);
          }
          // The event types that arrived live since the join was sent: a seed frame of such a type is older than
          // what the widget already has, so it is dropped.
          var liveSinceJoin = {};
          var seedFrames = []; // the last join's seed, kept for handlers that register after it
          function replaySeed(deliver) {
            seedFrames.forEach(function (f) { if (!liveSinceJoin[f.eventType]) deliver(f); });
          }
          // meta tells a handler whether this is a replayed seed frame ({ replay: true, occurredAt }) or a live one.
          function emit(type, data, meta) {
            var m = meta || { replay: false };
            if (!m.replay) liveSinceJoin[type] = true;
            (handlers[type] || []).forEach(function (fn) { run(fn, data, type, m); });
            anyHandlers.forEach(function (fn) { run(fn, type, data, m); });
          }
          // Frames come oldest first, from the join answer; they go to the same handlers the live events use.
          function applySeed(frames) {
            seedFrames = (Array.isArray(frames) ? frames : [])
              .filter(function (f) { return f && f.eventType; })
              .map(function (f) {
                return { eventType: f.eventType, data: f.data == null ? {} : f.data, meta: { replay: true, occurredAt: f.occurredAt } };
              });
            replaySeed(function (f) { emit(f.eventType, f.data, f.meta); });
          }
          // The look: the widget's `overlayTheme` setting picks the token set in /overlay/theme.css (a `theme`
          // parameter in the address wins, for a preview), and the colour the streamer chose replaces the theme's
          // own main colour. Each theme has one main colour variable (print: its surface; the others: their accent),
          // and every colour the theme derives from it follows. An empty colour, "reset", a colour that is already
          // some theme's main colour (the default the settings form shows), or a default accent from before the
          // themes, all mean "the theme's own colour". The layout settings edgeOffset (px), scale (%) and the four side
          // margins (px; an empty side keeps the edge distance) set the layout variables the placed parts read.
          var THEMES = ["sticker", "ink", "print", "classic"];
          var MAIN_VAR = { sticker: "--nnz-accent", ink: "--nnz-accent", print: "--nnz-surface", classic: "--nnz-accent" };
          var MAIN_COLOR = { sticker: "#ff2d6f", ink: "#c8ff2e", print: "#d4ff3a", classic: "#9146ff" };
          var LEGACY_ACCENTS = ["#9146ff", "#f4b942"];
          // The chat box once had its own theme setting; a bag that still holds it and has no overlayTheme keeps that look.
          var LEGACY_THEMES = { dark: "classic", light: "sticker", transparent: "ink" };
          function isThemeOwnColor(color) {
            return !color || color === "reset" || LEGACY_ACCENTS.indexOf(color) >= 0
              || THEMES.some(function (t) { return MAIN_COLOR[t] === color; });
          }
          function applyLayout(root, s) {
            var edge = Number(s.edgeOffset);
            if (s.edgeOffset !== "" && s.edgeOffset != null && isFinite(edge) && edge >= 0) root.style.setProperty("--nnz-edge", Math.min(edge, 2000) + "px");
            else root.style.removeProperty("--nnz-edge");
            ["Top", "Right", "Bottom", "Left"].forEach(function (side) {
              var raw = s["margin" + side];
              var px = Number(raw);
              var name = "--nnz-m-" + side.toLowerCase();
              if (raw !== "" && raw != null && isFinite(px) && px >= 0) root.style.setProperty(name, Math.min(px, 2000) + "px");
              else root.style.removeProperty(name);
            });
            var scale = Number(s.scale);
            if (s.scale !== "" && s.scale != null && isFinite(scale) && scale > 0) root.style.setProperty("--nnz-scale", String(Math.min(200, Math.max(50, scale)) / 100));
            else root.style.removeProperty("--nnz-scale");
            applyFit(root, s);
          }
          // A first-party overlay is drawn for designWidth x designHeight; in a smaller browser source the whole
          // page zooms out so the overlay fits, without clipping. It never zooms in: in a bigger source the overlay
          // keeps its design size and its anchor places it. Under that zoom 1vw still measures the raw window, so
          // --nnz-vw and --nnz-vh hold one percent of it in zoomed pixels: a widget sizes by those.
          function applyFit(root, s) {
            var w = Number(s.designWidth), h = Number(s.designHeight);
            var vw = typeof window === "undefined" ? 0 : window.innerWidth, vh = typeof window === "undefined" ? 0 : window.innerHeight;
            if (!(w > 0 && h > 0 && vw > 0 && vh > 0)) {
              ["zoom", "--nnz-vw", "--nnz-vh"].forEach(function (v) { root.style.removeProperty(v); });
              return;
            }
            // pageFit=false: a fixed overlay keeps its text size at any source size and pins its own content to
            // its anchor, so the page never zooms. 1vw still reads as one percent of the window.
            if (s.pageFit === false || s.pageFit === "false") {
              root.style.removeProperty("zoom");
              root.style.setProperty("--nnz-vw", Math.round(vw * 100) / 10000 + "px");
              root.style.setProperty("--nnz-vh", Math.round(vh * 100) / 10000 + "px");
              return;
            }
            var zoom = Math.min(1, vw / w, vh / h);
            var percent = function (size) { return Math.round(size / zoom * 100) / 10000 + "px"; };
            root.style.setProperty("zoom", String(zoom));
            root.style.setProperty("--nnz-vw", percent(vw));
            root.style.setProperty("--nnz-vh", percent(vh));
          }
          if (typeof window !== "undefined" && window.addEventListener)
            window.addEventListener("resize", function () { applyFit(document.documentElement, currentSettings || {}); });
          // Text on a chosen color is black or white, whichever reads better (WCAG contrast against the color).
          function luminance(rgb) {
            var c = rgb.map(function (v) {
              v = v / 255;
              return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4);
            });
            return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
          }
          function rgbOf(hex) {
            return [1, 3, 5].map(function (i) { return parseInt(hex.substr(i, 2), 16); });
          }
          function inkFor(hex) {
            // Compared with the real dark ink (#121212), not pure black, so a mid grey gets the ink that truly reads.
            var lum = luminance(rgbOf(hex));
            var dark = luminance(rgbOf("#121212"));
            return (lum + 0.05) / (dark + 0.05) >= 1.05 / (lum + 0.05) ? "#121212" : "#ffffff";
          }
          // Muted type keeps its soft look, but never below WCAG AA (4.5:1) on the chosen color: the ink grows
          // more opaque until it reads.
          function mutedFor(ink, hex) {
            var inkRgb = rgbOf(ink === "#ffffff" ? "#ffffff" : "#121212");
            var back = rgbOf(hex);
            var lumBack = luminance(back);
            for (var a = ink === "#ffffff" ? 0.78 : 0.74; a < 1; a += 0.02) {
              var mixed = inkRgb.map(function (v, i) { return Math.round(v * a + back[i] * (1 - a)); });
              var lumMix = luminance(mixed);
              var ratio = (Math.max(lumMix, lumBack) + 0.05) / (Math.min(lumMix, lumBack) + 0.05);
              if (ratio >= 4.5) return "rgba(" + inkRgb.join(", ") + ", " + a.toFixed(2) + ")";
            }
            return ink;
          }
          function applyInk(root, theme, color) {
            var ink = inkFor(color);
            if (MAIN_VAR[theme] === "--nnz-accent") { root.style.setProperty("--nnz-on-accent", ink); return; }
            // Print's chosen color is the surface: all its type follows, and accent type takes the ink too.
            root.style.setProperty("--nnz-text", ink);
            root.style.setProperty("--nnz-muted", mutedFor(ink, color));
            root.style.setProperty("--nnz-accent", ink);
          }
          function applyTheme(s) {
            var root = typeof document === "undefined" ? null : document.documentElement;
            if (!root || typeof root.setAttribute !== "function" || !root.style) return;
            // A saved bag carries both keys. The old chat box theme counts while overlayTheme is missing or still
            // its untouched default (the first theme); a theme the streamer chose on purpose wins.
            var legacy = typeof s.theme === "string" && Object.prototype.hasOwnProperty.call(LEGACY_THEMES, s.theme) ? LEGACY_THEMES[s.theme] : null;
            var chosen = !s.overlayTheme || s.overlayTheme === THEMES[0] ? (legacy || s.overlayTheme) : s.overlayTheme;
            var wanted = params.get("theme") || chosen;
            var theme = THEMES.indexOf(wanted) >= 0 ? wanted : THEMES[0];
            root.setAttribute("data-nnz-theme", theme);
            var color = typeof s.accentColor === "string" ? s.accentColor.trim().toLowerCase() : "";
            root.style.removeProperty("--nnz-accent");
            root.style.removeProperty("--nnz-surface");
            // The color order: the widget's own color, then the channel's global color, then the theme's own.
            var global = typeof s.globalAccentColor === "string" ? s.globalAccentColor.trim().toLowerCase() : "";
            var winner = !isThemeOwnColor(color) ? color : (/^#[0-9a-f]{6}$/.test(global) ? global : "");
            ["--nnz-on-accent", "--nnz-text", "--nnz-muted", "--nnz-accent"].forEach(function (v) { if (v !== MAIN_VAR[theme]) root.style.removeProperty(v); });
            if (winner) {
              root.style.setProperty(MAIN_VAR[theme], winner);
              applyInk(root, theme, winner);
            }
            applyLayout(root, s);
          }
          applyTheme(currentSettings);
          // The object defineSettings returned stays the one object for the widget's life, like a Vue prop: a
          // change updates it in place, so code that kept it reads the new values.
          function applySettings(s) {
            if (!s || typeof s !== "object") return;
            if (s !== currentSettings) {
              Object.keys(currentSettings).forEach(function (key) { delete currentSettings[key]; });
              Object.keys(s).forEach(function (key) { currentSettings[key] = s[key]; });
            }
            applyTheme(currentSettings);
            settingsHandlers.forEach(function (fn) { run(fn, currentSettings); });
          }

          // ── The widget's own SignalR (JSON protocol) connection to the overlay hub ──
          // The long-lived overlay token never rides on the WebSocket URL: it is exchanged, over a plain
          // fetch() (which CAN carry a header, unlike the WS upgrade OBS browser sources use), for a
          // short-lived single-use ticket — only THAT appears in the hub query string. A fresh ticket is
          // fetched before every connect (including reconnects), since a ticket burns on first use.
          function wsUrl(ticket) {
            var proto = location.protocol === "https:" ? "wss://" : "ws://";
            return proto + location.host + "/hubs/overlay?ticket=" + encodeURIComponent(ticket || "");
          }

          // Visible-in-OBS banner for a rejected token — "silently blank" is the bug this exists to prevent
          // (S062): a streamer glancing at their OBS preview must SEE that a widget's token was revoked or
          // is otherwise wrong, not just an empty browser source with an error only visible in devtools.
          var BANNER_ID = "__nomnomz_overlay_banner";
          function showBanner(message) {
            var el = document.getElementById(BANNER_ID);
            if (!el) {
              el = document.createElement("div");
              el.id = BANNER_ID;
              el.style.cssText =
                "position:fixed;left:8px;top:8px;z-index:2147483647;padding:6px 12px;" +
                "background:rgba(153,27,27,.9);color:#fff;border-radius:6px;" +
                "font:13px system-ui,sans-serif;max-width:80vw";
              (document.body || document.documentElement).appendChild(el);
            }
            el.textContent = message;
          }
          function hideBanner() {
            var el = document.getElementById(BANNER_ID);
            if (el) el.parentNode.removeChild(el);
          }

          function fetchTicket() {
            return fetch("/overlay/ticket", { method: "POST", headers: { "X-Overlay-Token": token || "" } })
              .then(function (r) {
                if (r.status === 401 || r.status === 403) {
                  var err = new Error("ticket rejected: " + r.status);
                  err.rejected = true;
                  throw err;
                }
                if (!r.ok) throw new Error("ticket request failed: " + r.status);
                return r.json();
              })
              .then(function (body) { return body.ticket; });
          }

          function connect() {
            if (!token) {
              console.error("[widget] missing token — cannot connect to the overlay hub");
              showBanner("Widget token invalid or revoked — reconnect from the dashboard");
              return;
            }
            fetchTicket().then(function (ticket) { hideBanner(); openSocket(ticket); }).catch(function (e) {
              console.error("[widget] could not obtain an overlay ticket:", e);
              if (e && e.rejected)
                showBanner("Widget token invalid or revoked — reconnect from the dashboard");
              setTimeout(connect, backoffMs);
              backoffMs = Math.min(backoffMs * 2, 30000);
            });
          }

          function openSocket(ticket) {
            ws = new WebSocket(wsUrl(ticket));
            var handshaken = false;

            ws.onopen = function () { ws.send(JSON.stringify({ protocol: "json", version: 1 }) + RS); };

            ws.onmessage = function (evt) {
              String(evt.data).split(RS).forEach(function (segment) {
                if (!segment) return;
                var msg; try { msg = JSON.parse(segment); } catch (_) { return; }

                if (!handshaken) {
                  handshaken = true;
                  if (msg.error) { console.error("[widget] handshake rejected:", msg.error); ws.close(); return; }
                  backoffMs = 1000;
                  liveSinceJoin = {};
                  seedFrames = [];
                  if (widgetId)
                    ws.send(JSON.stringify({ type: 1, invocationId: "join", target: "JoinWidgetWithSdk", arguments: [widgetId, window.WIDGET_PAGE_VERSION || "__SDK_VERSION__"] }) + RS);
                  return;
                }

                if (msg.type === 1) dispatch(msg.target, msg.arguments || []);
                else if (msg.type === 3 && pendingActions[msg.invocationId]) settleAction(msg);
                else if (msg.type === 3 && msg.invocationId === "join" && msg.result) {
                  // JoinWidgetResponse.initialState IS the saved Widget.Settings bag — deliver it on
                  // EVERY join, first connect or reconnect alike, so a widget resumes real, current
                  // state after a dropped connection without ever needing a manual OBS reload. A stale
                  // in-page config is refreshed by this same re-apply, not by throwing the page away.
                  if (msg.result.initialState) applySettings(msg.result.initialState);
                  applySeed(msg.result.seed);
                  ws.send(JSON.stringify({ type: 1, target: "WidgetReady", arguments: [widgetId] }) + RS);
                  if (msg.result.success === true) { subscribeReady = true; sendSubscribe(); }
                }
              });
            };

            ws.onclose = function () { subscribeReady = false; failPendingActions(); setTimeout(connect, backoffMs); backoffMs = Math.min(backoffMs * 2, 30000); };
            ws.onerror = function () { try { ws.close(); } catch (_) {} };
          }

          // ── Shared audio bus: every widget page gets working sound playback for free, without a
          // single line of widget code. Sound clips and self-host/BYOK TTS both arrive as PlaySound
          // (a server-rendered audio URL). Widgets that want to react visually still get the raw events via on(...).
          var soundHandles = {}; // handle -> HTMLAudioElement, for StopSound(handle) / StopSound(all)
          // One audio lane (UF·T9): TTS lines and clips started with no handle share ttsQueue, in arrival
          // order, and only the head plays — so a line and a clip never overlap. S-OBS-06: the unhandled
          // clip PLAYING now is currentSound, and a new unhandled clip stops it and plays at once, ahead of
          // whatever waits. A handle is its own independent slot, outside the lane (stopped only by its own
          // handle, or by StopSound(all)); a looping handled clip therefore never holds TTS back.
          var currentSound = null;

          function playSound(payload) {
            // A visual cue owns its timing. It plays on this Audio page, outside the unrelated TTS/clip lane.
            if (payload.synced && !payload.handle) {
              var synced = document.createElement("audio");
              synced.src = payload.playbackUrl;
              var syncedVolume = payload.volume == null ? NaN : Number(payload.volume);
              synced.volume = Math.max(0, Math.min(100, isFinite(syncedVolume) ? syncedVolume : 100)) / 100;
              synced.play().catch(function (e) { report("audio playback blocked: " + ((e && e.message) || e)); });
              return;
            }
            var replaced = false;
            if (payload.handle) {
              var existingHandled = soundHandles[payload.handle];
              if (existingHandled) existingHandled.pause();
            } else if (currentSound) {
              currentSound.pause();
              ttsQueue.shift();
              currentSound = null;
              replaced = true;
            }

            var el = document.createElement("audio");
            el.preload = "auto";
            el.src = payload.playbackUrl;
            var volume = payload.volume == null ? NaN : Number(payload.volume);
            el.volume = Math.max(0, Math.min(100, isFinite(volume) ? volume : 100)) / 100;
            if (payload.handle) {
              soundHandles[payload.handle] = el;
              el.addEventListener("ended", function () {
                if (soundHandles[payload.handle] === el) delete soundHandles[payload.handle];
              });
              el.play().catch(function (e) { report("audio playback blocked: " + ((e && e.message) || e)); });
              return;
            }
            el.isClip = true;
            if (replaced) ttsQueue.unshift(el); else ttsQueue.push(el);
            if (replaced || ttsQueue.length === 1) playNextTts();
          }

          // The lane plays one item at a time — overlapping voices are unintelligible, and a busy chat can
          // dispatch several TTS lines within a second.
          var ttsQueue = [];
          // How long before a spoken line ends the next one starts. A line's last moments are silence (the
          // synthesiser pads it), and waiting for the "ended" event adds a further delay, so starting on the
          // event leaves an audible gap between two lines.
          var ttsHandoffLeadMs = 120;
          // Set by a dashboard-pushed "pause" control; playNextTts refuses to advance onto a TTS line while
          // true, and a fresh line arriving mid-pause is queued but not auto-started (see speakTts below).
          // A paused line stays at the head, so it holds the clips behind it until resume.
          var ttsPaused = false;
          // Starts the next line a little before this spoken line ends. advance() runs once: it only acts
          // while this line is at the head, so the "ended" event that follows does not skip a second line.
          function armHandoff(el, advance) {
            if (el.isClip || el.handoffArmed) return;
            el.handoffArmed = true;
            var arm = function () {
              if (!isFinite(el.duration)) return;
              var remainingMs = (el.duration - el.currentTime) * 1000 - ttsHandoffLeadMs;
              window.setTimeout(function () {
                if (ttsQueue[0] === el && ttsQueue.length > 1 && !el.paused && !ttsPaused) advance();
              }, Math.max(0, remainingMs));
            };
            if (isFinite(el.duration)) arm(); else el.addEventListener("loadedmetadata", arm, { once: true });
          }

          function playNextTts() {
            var el = ttsQueue[0];
            if (!el || (ttsPaused && !el.isClip)) return;
            if (el.isClip) currentSound = el;
            var advance = function () {
              if (ttsQueue[0] !== el) return;
              ttsQueue.shift();
              if (currentSound === el) currentSound = null;
              playNextTts();
            };
            // Listeners go on once per element: a pause then resume calls this again for the same element.
            if (!el.ttsListening) {
              el.ttsListening = true;
              el.addEventListener("ended", advance);
              el.addEventListener("error", advance);
            }
            el.play().then(function () { armHandoff(el, advance); }).catch(function (e) {
              report(el.isClip ? "audio playback blocked: " + ((e && e.message) || e) : "tts playback blocked: " + ((e && e.message) || e));
              advance();
            });
          }

          // Dashboard-driven live queue controls (skip/clear/pause/resume) — pushed as a "TtsQueueControl"
          // hub target from TtsConfigController's playback/* endpoints. The server never sees what is
          // queued or playing (that state lives only here), so these mutate ttsQueue/ttsPaused directly.
          // They act on TTS lines only: a clip in the lane is left to play, and is started when its turn comes.
          function ttsSkip() {
            var el = ttsQueue[0];
            if (el && !el.isClip) { el.pause(); ttsQueue.shift(); }
            playNextTts();
          }
          function ttsClear() {
            var el = ttsQueue[0];
            var lineWasPlaying = el && !el.isClip;
            if (lineWasPlaying) el.pause();
            ttsQueue = ttsQueue.filter(function (queued) { return queued.isClip; });
            if (lineWasPlaying) playNextTts();
          }
          function ttsPause() {
            ttsPaused = true;
            var el = ttsQueue[0];
            if (el && !el.isClip) el.pause();
          }
          function ttsResume() {
            ttsPaused = false;
            playNextTts();
          }
          function ttsQueueControl(data) {
            switch ((data || {}).action) {
              case "skip": ttsSkip(); break;
              case "clear": ttsClear(); break;
              case "pause": ttsPause(); break;
              case "resume": ttsResume(); break;
              default: break;
            }
          }

          // Stops the unhandled clip that is playing and lets the lane move on to whatever waits behind it.
          function stopCurrentClip() {
            if (!currentSound) return;
            currentSound.pause();
            ttsQueue.shift();
            currentSound = null;
            playNextTts();
          }

          function stopSound(payload) {
            if (payload.all) {
              stopCurrentClip();
              Object.keys(soundHandles).forEach(function (h) { soundHandles[h].pause(); delete soundHandles[h]; });
              return;
            }
            if (payload.handle) {
              var el = soundHandles[payload.handle];
              if (el) { el.pause(); delete soundHandles[payload.handle]; }
              return;
            }
            stopCurrentClip();
          }

          // Synced lines play at once, outside the lane; kept here only so a retraction can stop them too.
          var syncedTts = [];

          // Moderation retraction (widgets-overlays.md §2a): a deleted message stops its line, a ban or timeout
          // (no message id) stops every line of that viewer. Clips are not speech and are never touched.
          function isRetracted(el, payload) {
            if (el.isClip) return false;
            if (payload.sourceMessageId) return el.sourceMessageId === payload.sourceMessageId;
            return !!payload.authorUserId && el.authorUserId === payload.authorUserId;
          }

          function retractTts(payload) {
            var head = ttsQueue[0];
            var headRetracted = !!head && isRetracted(head, payload);
            if (headRetracted) head.pause();
            ttsQueue = ttsQueue.filter(function (el) { return !isRetracted(el, payload); });
            syncedTts = syncedTts.filter(function (el) {
              if (!isRetracted(el, payload)) return true;
              el.pause();
              return false;
            });
            if (headRetracted) playNextTts();
          }

          function speakTts(payload) {
            // Server-synthesised audio is the only path: OBS captures a browser source's media elements, so
            // a line with no audio URL is reported and dropped.
            if (payload.audioUrl) {
              var tts = document.createElement("audio");
              // A new audio element fetches only its metadata until it plays. Buffering the whole line now means a
              // queued line is ready the moment the line before it ends.
              tts.preload = "auto";
              tts.src = payload.audioUrl;
              var vol = (payload.options || {}).volume;
              tts.volume = vol == null ? 1 : Math.max(0, Math.min(1, Number(vol)));
              // The chat message and the viewer the line came from, so a moderation retraction can stop it.
              tts.sourceMessageId = payload.sourceMessageId || null;
              tts.authorUserId = payload.authorUserId || null;
              if (payload.synced) {
                syncedTts.push(tts);
                tts.addEventListener("ended", function () { syncedTts = syncedTts.filter(function (el) { return el !== tts; }); });
                tts.play().catch(function (e) { report("tts playback blocked: " + ((e && e.message) || e)); });
                return;
              }
              ttsQueue.push(tts);
              if (ttsQueue.length === 1) playNextTts();
              return;
            }
            report("tts line without audio dropped");
          }

          // The generic feed carries each event's data as JSON text (OverlayEventDto.Payload).
          function feedData(payload) {
            if (typeof payload !== "string") return payload;
            try { return JSON.parse(payload); } catch (_) { return payload; }
          }

          function dispatch(target, args) {
            switch (target) {
              case "WidgetEvent": {
                var e = args[0] || {};
                var data = e.data == null ? {} : e.data;
                // Widget events are for visuals only: audio plays solely from the raw targets below, which the
                // server sends to the one audio page, so no sound is ever played twice.
                // test: a dashboard preview. A widget shows it, then keeps its real value (it must not store it).
                emit(e.eventType, data, { replay: false, test: e.isTest === true });
                break;
              }
              case "WidgetSettingsChanged": applySettings((args[0] || {}).settings || {}); break;
              case "WidgetReload": location.reload(); break;
              case "Event": { var oe = args[0] || {}; emit(oe.type, feedData(oe.payload)); break; }
              // Raw hub targets: the server sends these to the channel's one audio page only (the Audio source
              // page only), and this is the only place the SDK plays sound.
              case "PlaySound": { var ps = args[0] || {}; playSound(ps); emit("play_sound", ps); break; }
              case "StopSound": { var ss = args[0] || {}; stopSound(ss); emit("stop_sound", ss); break; }
              case "TtsSpeak": { var ts = args[0] || {}; speakTts(ts); emit("tts_speak", ts); break; }
              case "TtsQueueControl": ttsQueueControl(args[0] || {}); break;
              case "Retract": retractTts(args[0] || {}); break;
              default: break;
            }
          }

          // ── Actions: run one pipeline action as the channel owner (widget-sdk.md §8). The hub answers every
          // call; a refused or failed action resolves with success=false and the reason, so only a missing
          // connection rejects.
          function invokeAction(actionType, params, variables) {
            return callHub("InvokeAction", [widgetId, String(actionType), params || null, textValues(variables)]);
          }

          // Resolves true for the first open copy of this widget to claim the key, false for every other copy.
          function claim(key) {
            return callHub("ClaimOnce", [widgetId, String(key)]);
          }

          // A YouTube player page reports what it plays; the hub counts it only for this page's own widget.
          function reportYouTubePlayerState(videoId, state, positionMs) {
            return callHub("ReportYouTubePlayerState", [widgetId, String(videoId), String(state), Math.round(Number(positionMs) || 0)]);
          }

          // The media-share page reports its player (idle, playing, paused, ended or error) for the request it plays.
          function reportMediaSharePlayerState(requestId, state, positionSeconds, durationSeconds, volume) {
            return callHub("ReportMediaSharePlayerState", [
              widgetId,
              requestId ? String(requestId) : "",
              String(state),
              Math.round(Number(positionSeconds) || 0),
              Math.round(Number(durationSeconds) || 0),
              Math.round(Number(volume) || 0),
            ]);
          }

          function callHub(target, args) {
            return new Promise(function (resolve, reject) {
              if (!widgetId || !ws || ws.readyState !== WebSocket.OPEN) {
                reject(new Error("The overlay is not connected to the bot."));
                return;
              }
              var id = "action-" + (++nextActionId);
              pendingActions[id] = { resolve: resolve, reject: reject };
              ws.send(JSON.stringify({ type: 1, invocationId: id, target: target, arguments: args }) + RS);
            });
          }

          // The hub takes variables as text, the same as a pipeline's.
          function textValues(variables) {
            if (!variables) return null;
            var out = {};
            Object.keys(variables).forEach(function (k) { if (variables[k] != null) out[k] = String(variables[k]); });
            return out;
          }

          function settleAction(msg) {
            var call = pendingActions[msg.invocationId];
            delete pendingActions[msg.invocationId];
            if (msg.error) call.reject(new Error(msg.error));
            else call.resolve(msg.result);
          }

          function failPendingActions() {
            Object.keys(pendingActions).forEach(function (id) {
              pendingActions[id].reject(new Error("The overlay lost its connection to the bot."));
              delete pendingActions[id];
            });
          }

          // Keep-alive: the hub evicts silent clients (~30s); ping well under it.
          setInterval(function () {
            if (ws && ws.readyState === WebSocket.OPEN) ws.send(JSON.stringify({ type: 6 }) + RS);
          }, 15000);

          // Surface uncaught widget errors to the server (runtime health).
          window.addEventListener("error", function (e) { report((e && e.message) || "script error"); });
          window.addEventListener("unhandledrejection", function (e) { report((e && e.reason && e.reason.message) || "unhandled rejection"); });

          // ── Data reads: the widget's own snapshots over REST. The SDK sends the token in a header, so the
          // widget never holds or parses it. A failed read rejects; spotify.playbackToken never rejects.
          function readData(path) {
            return fetch("/api/v1/overlay/" + path, { headers: { "X-Overlay-Token": token || "" } })
              .then(function (r) {
                if (!r.ok) {
                  var err = new Error("overlay data request failed: " + r.status);
                  err.status = r.status;
                  throw err;
                }
                return r.json();
              })
              .then(function (body) { return body ? body.data : null; });
          }

          function nowPlaying() { return readData("now-playing").then(function (d) { return d == null ? null : d; }); }
          function queue() { return readData("queue").then(function (d) { return d || []; }); }
          function storage(key) {
            return readData("storage/" + encodeURIComponent(String(key))).then(function (d) { return d == null ? null : d; });
          }

          // Any metrics of one stream by key; a wrong key or a missing stream rejects (400/404).
          function streamStats(options) {
            var o = options || {};
            var q = "stream-stats?metrics=" + encodeURIComponent((o.metrics || []).join(","));
            if (o.stream) q += "&streamId=" + encodeURIComponent(String(o.stream));
            return readData(q);
          }

          // A short-lived Spotify token for the Web Playback SDK. 401/403 is "blocked" (not allowed to play),
          // anything else that fails is "error"; the widget picks its own message for each.
          function playbackToken() {
            return readData("spotify-token")
              .then(function (t) { return t ? { token: String(t) } : { error: "error" }; })
              .catch(function (e) { return { error: e && (e.status === 401 || e.status === 403) ? "blocked" : "error" }; });
          }

          // Renders a template for this channel through the one resolver; rejects on empty or oversized input.
          function renderTemplate(template, values) {
            var q = "template-render?template=" + encodeURIComponent(String(template == null ? "" : template));
            if (values != null) q += "&values=" + encodeURIComponent(JSON.stringify(values));
            return readData(q).then(function (text) { return text == null ? "" : String(text); });
          }

          // A drop-game theme pack: its manifest and the URL its art paths resolve against. An unknown id serves the default pack.
          function dropPack(id) {
            var url = new URL("/overlay/drop-packs/" + encodeURIComponent(String(id || "parachute")) + "/pack.json", location.href).href;
            return fetch(url)
              .then(function (r) {
                if (!r.ok) {
                  var err = new Error("drop pack request failed: " + r.status);
                  err.status = r.status;
                  throw err;
                }
                return r.json();
              })
              .then(function (manifest) { return { url: url, manifest: manifest }; });
          }

          // The text of one drop-pack file (an inline drawing), by the URL dropPack resolved. Only pack files load.
          function dropArt(url) {
            var target = new URL(String(url), location.href);
            if (target.origin !== location.origin || target.pathname.indexOf("/overlay/drop-packs/") !== 0)
              return Promise.reject(new Error("not a drop pack file: " + target.pathname));
            return fetch(target.href).then(function (r) {
              if (!r.ok) {
                var err = new Error("drop pack file request failed: " + r.status);
                err.status = r.status;
                throw err;
              }
              return r.text();
            });
          }

          // The overlay image endpoint serves a WebP at the width bucket of w, so a widget never loads a source image
          // larger than it draws. The helper only builds the address; widgets keep the raw source URL in their data.
          var IMAGE_PATH = "/api/v1/overlay/images";
          function pageOrigin() {
            var origin = typeof location !== "undefined" ? location.origin : "";
            return origin && origin !== "null" ? origin : "";
          }
          function image(url, cssPx) {
            var src = url == null ? "" : String(url);
            if (!src || /^(data|blob):/i.test(src) || /\.svg([?#]|$)/i.test(src)) return src;
            var origin = pageOrigin();
            var absolute = src;
            if (/^\/\//.test(src)) absolute = "https:" + src;
            else if (src.charAt(0) === "/") absolute = origin + src;
            else if (!/^[a-z][a-z0-9+.-]*:/i.test(src) && origin) absolute = origin + "/" + src;
            if (!/^https:\/\//i.test(absolute) || absolute.indexOf(origin + IMAGE_PATH + "?") === 0) return src;
            var drawn = Number(cssPx);
            if (!(drawn > 0)) return src;
            var width = Math.min(1024, Math.max(1, Math.ceil(drawn * 2)));
            return IMAGE_PATH + "?src=" + encodeURIComponent(absolute) + "&w=" + width;
          }
          // An optimized image that fails to load is retried once from its original source. The widget's own error
          // handler does not see the first failure, so it cannot hide an image that is being retried.
          function retryOriginal(e) {
            var img = e && e.target;
            if (!img || img.tagName !== "IMG") return;
            var src = String(img.src || "");
            // The mark holds the address that was retried: Vue reuses an img for the next image, which gets its own retry.
            if (img.getAttribute("data-nnz-image-retried") === src) return;
            var found = src.indexOf(IMAGE_PATH + "?") >= 0 ? /[?&]src=([^&]*)/.exec(src) : null;
            if (!found) return;
            try {
              var original = decodeURIComponent(found[1]);
              img.setAttribute("data-nnz-image-retried", src);
              e.stopPropagation();
              img.src = original;
            } catch (_) {}
          }
          if (typeof document !== "undefined" && document.addEventListener) document.addEventListener("error", retryOriginal, true);

          var api = {
            image: image,
            on: on,
            off: off,
            onAny: onAny,
            onSettings: onSettings,
            defineSettings: defineSettings,
            reportError: report,
            actions: {
              invoke: invokeAction,
              claim: claim,
            },
            data: {
              nowPlaying: nowPlaying,
              queue: queue,
              storage: storage,
              streamStats: streamStats,
              dropPack: dropPack,
              dropArt: dropArt,
            },
            spotify: {
              playbackToken: playbackToken,
            },
            template: {
              render: renderTemplate,
            },
            widget: {
              get id() { return widgetId || ""; },
              get name() { return window.WIDGET_NAME || ""; },
            },
            reportYouTubePlayerState: reportYouTubePlayerState,
            reportMediaSharePlayerState: reportMediaSharePlayerState,
            get settings() { return currentSettings; },
          };
          window.NomNomz = api;

          connect();
        })();
        """;

    private static readonly string Hash = Convert
        .ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Sdk))
        )
        .ToLowerInvariant()[..12];

    private static readonly string Served = Sdk.Replace(VersionPlaceholder, Hash);

    /// <summary>
    /// The SDK's version: a hash of its own text, so it changes exactly when the script does. The host page
    /// loads <c>sdk.js?v={Version}</c> to bypass the hour-long cache, and the SDK reports it when it joins.
    /// </summary>
    public static string Version => Hash;

    /// <summary>The overlay SDK script. Long-cacheable — the content only changes with a bot upgrade.</summary>
    [HttpGet("sdk.js")]
    public IActionResult Get()
    {
        Response.Headers.CacheControl = "public, max-age=3600";
        return Content(Served, "application/javascript; charset=utf-8");
    }
}
