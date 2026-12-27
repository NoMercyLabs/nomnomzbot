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

using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.RateLimiting;

namespace NomNomzBot.Api.Controllers;

/// <summary>
/// Serves the voice-listener page (voice-triggers feature): a plain, no-build-step HTML+JS page meant to be
/// opened directly in a REAL Chrome browser tab — never added as an OBS browser source. OBS's CEF browser
/// source has the Web Speech API's <c>SpeechRecognition</c> disabled entirely (a confirmed, longstanding CEF
/// limitation), so this page cannot run inside OBS; it is a normal browser tab the streamer leaves open in the
/// background while streaming. It runs Chrome's free <c>webkitSpeechRecognition</c> in continuous mode,
/// auto-restarting on <c>onend</c>/<c>onerror</c> (Chrome silently stops continuous recognition periodically —
/// expected behavior, not a bug), and POSTs each transcript chunk to <c>VoiceTriggerReportController</c> using
/// the SAME <c>X-Overlay-Token</c> header the SDK uses — the token is embedded server-side from the URL's
/// <c>?token=</c> query, never typed by the streamer. Served anonymously; the token itself is the credential,
/// same trust model as <c>OverlaySdkController</c>. Every FINAL recognition chunk (never interim results — no
/// per-word network spam) is reported once, and <c>VoiceTriggerService.ReportAsync</c> does double duty: it
/// checks the chunk against defined trigger words AND persists it as a transcript segment against the
/// channel's current live stream, so the Analytics per-stream detail page can show the full spoken transcript.
/// </summary>
[ApiController]
[Route("voice-listener")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
public sealed class VoiceListenerPageController : ControllerBase
{
    // The listener is deliberately a single-file page, so authorize its one inline script with a fresh nonce
    // instead of weakening script-src with 'unsafe-inline'. SecurityHeadersMiddleware exempts this route from
    // the dashboard policy so the two do not intersect and reject the nonce-bearing script — which also means
    // this policy has to carry frame-ancestors itself: the page holds a live overlay token and must never be
    // framed (it is a real browser tab by design, never an OBS browser source).
    private static string ContentSecurityPolicy(string nonce) =>
        "default-src 'none'; "
        + $"script-src 'self' 'nonce-{nonce}'; "
        + "style-src 'self' 'unsafe-inline'; "
        + "connect-src 'self'; "
        + "base-uri 'none'; object-src 'none'; form-action 'none'; frame-ancestors 'none'";

    // The API's baseline response headers (Program.cs) disable the microphone on EVERY response
    // (microphone=()), which silently kills the one thing this page exists to do: webkitSpeechRecognition
    // needs mic permission, and under an empty allowlist Chrome refuses it before the permission prompt ever
    // appears — the page loads, the script runs, and it just reports "Microphone access was blocked".
    // So re-grant the microphone to THIS origin only, for this one response, and keep the other two features
    // switched off exactly as the baseline has them.
    private const string PermissionsPolicy = "geolocation=(), microphone=(self), camera=()";

    private const string PageTemplate = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8" />
        <meta name="viewport" content="width=device-width, initial-scale=1" />
        <title>NomNomzBot — Voice Listener</title>
        <style>
          body { font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; background:#0c0c12; color:#eee; margin:0; padding:24px; }
          .card { max-width:640px; margin:0 auto; background:#16161f; border:1px solid #2a2a38; border-radius:12px; padding:24px; }
          h1 { font-size:20px; margin:0 0 4px; }
          .sub { color:#9a9aab; font-size:13px; margin:0 0 20px; }
          .status { display:inline-flex; align-items:center; gap:8px; padding:6px 12px; border-radius:999px; font-size:13px; font-weight:600; }
          .status.listening { background:#123a1e; color:#4ade80; }
          .status.stopped { background:#3a1212; color:#f87171; }
          .dot { width:8px; height:8px; border-radius:50%; background:currentColor; }
          .transcript { margin-top:16px; min-height:64px; background:#0c0c12; border:1px solid #2a2a38; border-radius:8px; padding:12px; font-size:14px; color:#c7c7d6; white-space:pre-wrap; word-break:break-word; }
          .warn { margin-top:16px; padding:12px; border-radius:8px; background:#3a2a12; color:#facc15; font-size:13px; display:none; }
          .warn.show { display:block; }
          .heard { margin:16px 0 0; padding:0; list-style:none; font-size:13px; color:#c7c7d6; }
          .heard li { padding:6px 0; border-top:1px solid #2a2a38; }
          .heard .match { color:#4ade80; font-weight:600; }
          .heard .miss { color:#6f6f80; }
          .hint { margin-top:20px; font-size:12px; color:#6f6f80; line-height:1.5; }
        </style>
        </head>
        <body>
        <div class="card">
          <h1>Voice Listener</h1>
          <p class="sub">Keep this REAL Chrome tab open in the background while you stream. Do not add it as an OBS browser source.</p>
          <div id="status" class="status stopped"><span class="dot"></span><span id="statusText">Starting…</span></div>
          <div id="transcript" class="transcript">Say something. What the listener hears shows here.</div>
          <div id="warn" class="warn"></div>
          <ol id="heard" class="heard"></ol>
          <p class="hint">Chrome's built-in speech recognition turns your voice into text. This page sends NomNomzBot every phrase it hears, not only your trigger words. The bot uses them to count your trigger words. While you are live, it keeps them as the transcript of that stream. Live or not, it also records them in its event history. It does not delete either one on its own. It passes each phrase on to your overlays, and to the apps and webhooks you set up to receive it. Close this tab to stop: nothing is heard or counted until you open it again.</p>
        </div>
        <script nonce="__NONCE__">
        (function () {
          "use strict";
          var token = __TOKEN_JSON__;
          var statusEl = document.getElementById("status");
          var statusText = document.getElementById("statusText");
          var transcriptEl = document.getElementById("transcript");
          var warnEl = document.getElementById("warn");

          function setListening(on) {
            statusEl.className = "status " + (on ? "listening" : "stopped");
            statusText.textContent = on ? "Listening" : "Stopped — restarting…";
          }

          function warn(message) {
            warnEl.textContent = message;
            warnEl.className = "warn show";
          }

          var SpeechRecognition = window.SpeechRecognition || window.webkitSpeechRecognition;
          if (!SpeechRecognition) {
            warn("This browser has no speech recognition support. Open this page in a real Chrome browser tab.");
            setListening(false);
            return;
          }
          if (!token) {
            warn("Missing listener token — open this page from the Voice Triggers screen in the dashboard.");
            setListening(false);
            return;
          }

          var heardEl = document.getElementById("heard");
          var maxHeard = 20;

          // Every final chunk gets a row; the row then shows what the server said about it.
          function addHeard(transcript) {
            var row = document.createElement("li");
            var text = document.createElement("span");
            var verdict = document.createElement("span");
            text.textContent = transcript.trim() + " ";
            verdict.className = "miss";
            verdict.textContent = "(checking…)";
            row.appendChild(text);
            row.appendChild(verdict);
            heardEl.insertBefore(row, heardEl.firstChild);
            while (heardEl.children.length > maxHeard) heardEl.removeChild(heardEl.lastChild);
            return verdict;
          }

          function showVerdict(verdict, result) {
            if (result.fired) {
              verdict.className = "match";
              verdict.textContent = "Matched \"" + result.word + "\"" + (result.newCount != null ? " (count " + result.newCount + ")" : "");
              return;
            }
            verdict.className = "miss";
            verdict.textContent = "(no trigger word)";
          }

          function report(transcript) {
            var verdict = addHeard(transcript);
            fetch("/overlay/voice-trigger/report", {
              method: "POST",
              headers: { "Content-Type": "application/json", "X-Overlay-Token": token },
              body: JSON.stringify({ transcript: transcript })
            }).then(function (response) {
              if (response.status === 401) {
                verdict.textContent = "(not sent: this listener link is no longer valid)";
                return null;
              }
              if (!response.ok) {
                verdict.textContent = "(not sent: the bot answered " + response.status + ")";
                return null;
              }
              return response.json();
            }).then(function (result) {
              if (result) showVerdict(verdict, result);
            }).catch(function () {
              verdict.textContent = "(not sent: the bot could not be reached)";
            });
          }

          // One plain sentence per Web Speech error kind, so a silent stop is never silent.
          var errorText = {
            "no-speech": "No speech heard for a while. Still listening; check that the right microphone is selected.",
            "audio-capture": "No microphone found. Plug one in or pick one in Chrome's site settings, then reload.",
            "network": "Chrome's speech service could not be reached. Retrying.",
            "not-allowed": "Microphone access was blocked. Allow microphone access for this page and reload.",
            "service-not-allowed": "Chrome's speech service is switched off for this page. Allow it and reload.",
            "aborted": "Recognition was stopped. Restarting.",
            "language-not-supported": "This language is not supported by Chrome's speech service."
          };
          var blocked = false;
          var networkFailures = 0;

          function showError(kind) {
            warn(errorText[kind] || ("Speech recognition stopped: " + kind + ". Restarting."));
            if (kind === "not-allowed" || kind === "service-not-allowed" || kind === "audio-capture") blocked = true;
            networkFailures = kind === "network" ? networkFailures + 1 : 0;
          }

          // Back off when the speech service keeps failing, up to 30 seconds, so the tab never spins.
          function restartDelay() {
            if (networkFailures === 0) return 250;
            return Math.min(30000, 1000 * Math.pow(2, networkFailures - 1));
          }

          var recognition = null;
          var restarting = false;
          var hasMicrophone = false;

          // Tells the dashboard this tab is open, also while nobody speaks.
          function reportAlive() {
            if (!hasMicrophone || blocked) return;
            fetch("/overlay/voice-trigger/alive", {
              method: "POST",
              headers: { "X-Overlay-Token": token }
            }).catch(function () {});
          }
          setInterval(reportAlive, 20000);

          function start() {
            recognition = new SpeechRecognition();
            recognition.continuous = true;
            recognition.interimResults = true;
            recognition.lang = "en-US";

            recognition.onstart = function () { setListening(true); };
            recognition.onaudiostart = function () {
              if (blocked) return;
              warnEl.className = "warn";
              if (hasMicrophone) return;
              hasMicrophone = true;
              reportAlive();
            };

            recognition.onresult = function (event) {
              var text = "";
              for (var i = event.resultIndex; i < event.results.length; i++) {
                text += event.results[i][0].transcript;
                if (event.results[i].isFinal) report(event.results[i][0].transcript);
              }
              if (text) transcriptEl.textContent = text;
            };

            recognition.onerror = function (event) { showError(event.error); };

            // Chrome silently ends continuous recognition periodically — this is expected, not a failure.
            // Restart it so the streamer never has to babysit this tab.
            recognition.onend = function () {
              setListening(false);
              if (blocked) { statusText.textContent = "Stopped"; return; }
              if (restarting) return;
              restarting = true;
              setTimeout(function () { restarting = false; start(); }, restartDelay());
            };

            try { recognition.start(); } catch (e) { setTimeout(start, 1000); }
          }

          start();
        })();
        </script>
        </body>
        </html>
        """;

    /// <summary>Serves the listener page. The token travels only in the URL query the dashboard's copy-link button builds.</summary>
    [HttpGet]
    public IActionResult Get([FromQuery] string? token)
    {
        string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        string tokenJson = (token is null) switch
        {
            true => "null",
            false => System.Text.Json.JsonSerializer.Serialize(token),
        };
        string html = PageTemplate.Replace("__NONCE__", nonce).Replace("__TOKEN_JSON__", tokenJson);
        Response.Headers["Content-Security-Policy"] = ContentSecurityPolicy(nonce);
        Response.Headers["Permissions-Policy"] = PermissionsPolicy;
        return Content(html, "text/html; charset=utf-8");
    }
}
