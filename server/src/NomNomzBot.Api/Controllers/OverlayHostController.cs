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
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Api.Controllers;

/// <summary>
/// Serves the overlay page an OBS browser source loads, at the URL the widgets API hands out
/// (<c>/overlay?widgetId={id}&amp;token={overlayToken}</c>). Each widget gets its OWN standalone page: the server
/// injects that widget's config as globals (<c>window.WIDGET_SETTINGS/ID/EVENT_SUBSCRIPTIONS</c>) and the widget's
/// compiled bundle mounts DIRECTLY into <c>#app</c> as a real SPA (no shared shell, no iframe). The overlay SDK
/// (<c>/overlay/sdk.js</c>) opens the widget's own hub connection, reads the injected settings, and delivers the
/// channel's subscription-matched events. A <c>vanilla</c> widget's bundle is browser-ready HTML — the config +
/// SDK are injected into it; a framework (vue/react/…) bundle is a self-mounting module loaded after its runtime.
/// The page carries the overlay token (it gates the hub) but no user secrets, and is served anonymously.
/// </summary>
[ApiController]
[Route("overlay")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
public sealed class OverlayHostController : ControllerBase
{
    private readonly IWidgetService _widgetService;

    public OverlayHostController(IWidgetService widgetService)
    {
        _widgetService = widgetService;
    }

    /// <summary>The per-widget browser-source page. <c>token</c> gates the hub; <c>widgetId</c> selects the widget.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string? widgetId,
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(token))
            return Content(
                Placeholder("This overlay URL is missing its token."),
                "text/html; charset=utf-8"
            );

        if (string.IsNullOrWhiteSpace(widgetId))
            return Content(
                Placeholder("Add ?widgetId= to load a widget."),
                "text/html; charset=utf-8"
            );

        Result<OverlayManifest> manifest = await _widgetService.GetOverlayManifestAsync(token, ct);
        if (manifest.IsFailure)
            return Content(
                Placeholder("This overlay token is not valid.", LookAgain),
                "text/html; charset=utf-8"
            );

        OverlayWidgetEntry? entry = manifest.Value.Widgets.FirstOrDefault(w =>
            string.Equals(w.WidgetId.ToString(), widgetId, StringComparison.OrdinalIgnoreCase)
        );
        if (entry is null)
        {
            bool switchedOff = await _widgetService.IsSwitchedOffAsync(token, widgetId, ct);
            string page = switchedOff switch
            {
                true => SwitchedOffPage,
                false => Placeholder(
                    "That widget is not live on this channel (unknown or not built)."
                ),
            };
            return Content(page, "text/html; charset=utf-8");
        }

        // YouTube refuses an embed whose request carries no Referer (Error 153), and the site-wide policy sends
        // none. Cross-origin requests from a player page get the origin only, never the token in its address.
        if (WantsSpotifyPlayback(entry))
            Response.Headers["Referrer-Policy"] = PlayerReferrerPolicy;

        // A vanilla widget's bundle IS the page's HTML — inject config + SDK into it. A framework widget is a
        // self-mounting module the page loads after its runtime.
        if (string.Equals(entry.Framework, "vanilla", StringComparison.OrdinalIgnoreCase))
        {
            Result<OverlayBundle> bundle = await _widgetService.GetOverlayBundleAsync(
                token,
                widgetId,
                ct
            );
            if (bundle.IsFailure)
                return Content(
                    Placeholder("This widget has not been built yet."),
                    "text/html; charset=utf-8"
                );
            return Content(
                RenderVanillaPage(entry, bundle.Value.Content, token),
                "text/html; charset=utf-8"
            );
        }

        return Content(RenderFrameworkPage(entry, token), "text/html; charset=utf-8");
    }

    // ── Page rendering ──────────────────────────────────────────────────────

    /// <summary>The injected config block — the widget's live settings, id, name, and declared event subscriptions.
    /// Carries the CSP <paramref name="nonce"/> so this one legitimately-inline script runs under a strict
    /// <c>script-src</c> while any handler/script a widget later injects into the DOM (e.g. an html chat fragment via
    /// <c>v-html</c>) does not — the render layer never has to trust that its input was sanitised.</summary>
    private static string ConfigScript(OverlayWidgetEntry entry, string token, string nonce = "")
    {
        string nonceAttr = nonce.Length == 0 ? "" : $" nonce=\"{nonce}\"";
        return $$"""
            <script{{nonceAttr}}>
            window.WIDGET_ID={{JsLiteral(entry.WidgetId.ToString())}};
            window.WIDGET_TOKEN={{JsLiteral(token)}};
            window.WIDGET_NAME={{JsLiteral(entry.Name)}};
            window.WIDGET_SETTINGS={{JsLiteral(entry.Settings)}};
            window.WIDGET_EVENT_SUBSCRIPTIONS={{JsLiteral(entry.EventSubscriptions)}};
            window.WIDGET_PAGE_VERSION={{JsLiteral(OverlayPageVersion.Of(entry.ContentHash))}};
            </script>
            """;
    }

    /// <summary>
    /// The overlay's Content-Security-Policy for the framework page. <c>script-src 'self' 'nonce-…'</c> is the crux:
    /// the runtime, SDK, and bundle load from same-origin, the one inline config block carries the nonce, and
    /// EVERYTHING else — an inline <c>&lt;script&gt;</c> or an <c>onerror=</c>/<c>onclick=</c> a widget injects via
    /// <c>v-html</c> — is refused execution by the browser. So a chat html fragment that slips through unsanitised (a
    /// preview fire, a future emitter) can render markup but can never run script. Styles stay inline (Vue scoped
    /// styles); img/media/font load over https only; connect covers the SDK's same-origin hub socket. No eval — the
    /// widget bundles ship pre-compiled render functions.
    /// </summary>
    // Spotify's Web Playback SDK loads from here and creates its own hidden iframe here for EME/DRM audio
    // decoding — an SDK requirement, not something this bot controls.
    private const string SpotifySdkOrigin = "https://sdk.scdn.co";

    // The YouTube IFrame API loads iframe_api and its player script from here, and plays inside its own iframe.
    private const string YouTubeOrigin = "https://www.youtube.com";

    private const string AudioPlayerOrigins = SpotifySdkOrigin + " " + YouTubeOrigin;

    // The Media Share widget embeds an approved Twitch clip from here, and plays YouTube videos like the music page.
    private const string TwitchClipOrigin = "https://clips.twitch.tv";

    private const string MediaPlayerOrigins = AudioPlayerOrigins + " " + TwitchClipOrigin;

    private const string PlayerReferrerPolicy = "strict-origin-when-cross-origin";

    private static string ContentSecurityPolicy(
        string nonce,
        bool allowSpotifyPlayback = false,
        bool allowTwitchClips = false
    ) =>
        "default-src 'none'; "
        + $"script-src 'self' 'nonce-{nonce}'"
        + (allowSpotifyPlayback ? $" {AudioPlayerOrigins}; " : "; ")
        // Bunny Fonts: NomNomz.font('Open Sans') loads its style sheet (owner, 2026-12-08).
        + "style-src 'self' 'unsafe-inline' https://fonts.bunny.net; "
        // 'self' — same-origin at any scheme — matters on plain-http LAN/self-host origins where a
        // scheme-source of https: matches nothing; blob:/data: on media only, for client-synthesized
        // TTS audio (the legacy audioBase64 path and client_edge synthesis) — media can't script.
        + "img-src 'self' https: data:; "
        + "media-src 'self' https: blob: data:; "
        // 'self' for the overlay theme's own typeface (/overlay/theme/font-*.woff2).
        + "font-src 'self' https: data:; "
        + "connect-src 'self' https: wss: ws:; "
        + "base-uri 'none'; object-src 'none'; "
        + $"frame-src {FrameSources(allowSpotifyPlayback, allowTwitchClips)}; form-action 'none'";

    private static string FrameSources(bool allowSpotifyPlayback, bool allowTwitchClips)
    {
        if (!allowSpotifyPlayback)
            return "'none'";

        return allowTwitchClips ? MediaPlayerOrigins : AudioPlayerOrigins;
    }

    /// <summary>The system Audio widget (by its gallery key, never a user setting) always plays the bot's YouTube and
    /// Spotify audio, so it always gets the player CSP. Any other widget opts in with a truthy <c>enableAudio</c>
    /// setting (the OBS playback widget's opt-in); every other widget keeps the strict default.
    /// <c>Settings</c> values are plain CLR by the time they reach here (Widget.Settings' [VC:JSON] read side
    /// normalizes Newtonsoft JTokens to plain bool/string/etc — see JsonValueConverter.PlainObjectConverter), so
    /// this is a direct <c>bool</c> check, never a JToken/JsonElement one.</summary>
    private static bool WantsSpotifyPlayback(OverlayWidgetEntry entry) =>
        WidgetKeyAliases.Canonical(entry.GalleryKey)
            is WidgetKeyAliases.Audio
                or WidgetKeyAliases.MusicPlayer
                or WidgetKeyAliases.MediaShare
        || (entry.Settings.TryGetValue("enableAudio", out object? value) && value is true);

    /// <summary>A framework (vue/react/…) widget: config + runtime + SDK, then the self-mounting bundle into #app.</summary>
    private static string RenderFrameworkPage(OverlayWidgetEntry entry, string token)
    {
        string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        string runtimeTag = string.Equals(
            entry.Framework,
            "vue",
            StringComparison.OrdinalIgnoreCase
        ) switch
        {
            true => "<script src=\"/overlay/vue.js\"></script>",
            false => string.Empty,
        };
        string bundleUrl =
            $"/api/v1/overlay/bundle/{entry.WidgetId}?token={Uri.EscapeDataString(token)}&v={entry.ContentHash}";
        string csp = ContentSecurityPolicy(
            nonce,
            WantsSpotifyPlayback(entry),
            WidgetKeyAliases.Canonical(entry.GalleryKey) is WidgetKeyAliases.MediaShare
        );

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="{{csp}}">
            <title>{{System.Net.WebUtility.HtmlEncode(entry.Name)}} — NomNomzBot Overlay</title>
            <style>html,body{margin:0;padding:0;background:transparent;overflow:hidden}#app{position:fixed;inset:0}</style>
            <link rel="stylesheet" href="/overlay/theme.css?v={{OverlayThemeController.Version}}">
            {{ConfigScript(entry, token, nonce)}}
            {{runtimeTag}}
            <script src="/overlay/sdk.js?v={{OverlaySdkController.Version}}"></script>
            </head>
            <body>
            <div id="app"><script src="{{bundleUrl}}"></script></div>
            </body>
            </html>
            """;
    }

    /// <summary>A vanilla widget: its bundle is complete HTML — the config + SDK go in first, so they run before every
    /// widget script: right after the opening head tag, else after the opening body tag, else after the doctype.</summary>
    private static string RenderVanillaPage(
        OverlayWidgetEntry entry,
        string bundleHtml,
        string token
    )
    {
        string inject =
            ConfigScript(entry, token)
            + "\n<script src=\"/overlay/sdk.js?v="
            + OverlaySdkController.Version
            + "\"></script>";
        return WidgetHtml.InsertFirst(bundleHtml, inject);
    }

    /// <summary>Loads the page again by itself: the address of a restored channel works again, and nobody reloads OBS.</summary>
    private const string LookAgain = "<meta http-equiv=\"refresh\" content=\"30\">";

    // A switched-off widget shows nothing on stream, and looks again soon so switching it on brings it back.
    private const string SwitchedOffPage = """
        <!DOCTYPE html>
        <html lang="en">
        <head><meta charset="utf-8"><meta http-equiv="refresh" content="5"><title>NomNomzBot Overlay</title>
        <style>html,body{margin:0;background:transparent;overflow:hidden}</style></head>
        <body></body>
        </html>
        """;

    /// <summary>A transparent fallback page for the error cases (still an OBS-safe transparent surface).</summary>
    private static string Placeholder(string message, string head = "") =>
        $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head><meta charset="utf-8">{{head}}<title>NomNomzBot Overlay</title>
            <style>html,body{margin:0;background:transparent;overflow:hidden;font:13px system-ui,sans-serif;color:#fff}
            #m{position:fixed;left:8px;top:8px;padding:6px 12px;background:rgba(0,0,0,.6);border-radius:6px}</style></head>
            <body><div id="m">{{System.Net.WebUtility.HtmlEncode(message)}}</div></body>
            </html>
            """;

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>Serialize [value] to a script-safe JS literal — JSON with <c>&lt;/</c> neutralized so no injected
    /// value (a settings string, a widget name) can break out of the surrounding &lt;script&gt; element.</summary>
    private static string JsLiteral(object? value) =>
        JsonSerializer.Serialize(value).Replace("</", "<\\/", StringComparison.Ordinal);
}
