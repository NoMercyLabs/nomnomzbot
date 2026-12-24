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
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the overlay host serves each widget as its OWN standalone SPA: the widget's live settings + id +
/// subscriptions are injected as globals, its compiled bundle mounts directly into <c>#app</c> after the runtime
/// and SDK, and there is NO shared shell and NO iframe (the architecture the owner rejected). Bad token / unknown
/// widget degrade to a transparent placeholder, and an injected settings value cannot break out of its script.
/// </summary>
public sealed class OverlayHostControllerTests
{
    private static readonly Guid WidgetId = new("11111111-1111-1111-1111-111111111111");
    private const string Token = "overlay-token";

    private static OverlayHostController WithManifest(params OverlayWidgetEntry[] widgets)
    {
        IWidgetService service = Substitute.For<IWidgetService>();
        OverlayManifest manifest = new(Guid.NewGuid(), "nonce", [.. widgets]);
        service
            .GetOverlayManifestAsync(Token, Arg.Any<CancellationToken>())
            .Returns(Result<OverlayManifest>.Success(manifest));
        return new(service)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
    }

    private static OverlayWidgetEntry VueEntry(
        Dictionary<string, object?> settings,
        string? galleryKey = null
    ) =>
        new(
            WidgetId,
            "Chat Box",
            "vue",
            "unverified",
            $"/api/v1/overlay/bundle/{WidgetId}",
            "hash123",
            ["twitch.chat.message"],
            settings,
            galleryKey
        );

    private static async Task<string> BodyOf(IActionResult result)
    {
        ContentResult content = result.Should().BeOfType<ContentResult>().Subject;
        content.ContentType.Should().StartWith("text/html");
        await Task.CompletedTask;
        return content.Content ?? string.Empty;
    }

    [Fact]
    public async Task Serves_a_vue_widget_as_a_standalone_spa_with_its_injected_config()
    {
        OverlayHostController sut = WithManifest(
            VueEntry(new() { ["maxMessages"] = 5, ["accentColor"] = "#abcdef" })
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        // A real per-widget SPA: its own mount root, the runtime + SDK, and the widget's own bundle.
        html.Should()
            .Contain("<title>Chat Box", "the widget's name is in the document title for devtools")
            .And.Contain("id=\"app\"", "the widget mounts into its own root, not a shared shell")
            .And.Contain("/overlay/vue.js", "the Vue runtime loads before the bundle")
            .And.Contain("/overlay/sdk.js", "the SDK opens the widget's own hub connection")
            .And.Contain(
                $"/api/v1/overlay/bundle/{WidgetId}",
                "the widget serves its OWN compiled bundle"
            );

        // The config is injected server-side (this is the mechanism the owner asked for).
        html.Should()
            .Contain("window.WIDGET_SETTINGS", "settings are injected as a global")
            .And.Contain("\"maxMessages\":5", "the actual saved settings are injected verbatim")
            .And.Contain("\"accentColor\":\"#abcdef\"")
            .And.Contain("window.WIDGET_EVENT_SUBSCRIPTIONS")
            .And.Contain("twitch.chat.message", "the widget's declared subscriptions are injected")
            .And.Contain(
                $"window.WIDGET_ID=\"{WidgetId}\"",
                "the widget id is injected as a string literal"
            );

        // The rejected architecture must be gone.
        html.Should()
            .NotContain("<iframe", "the widget is a real SPA, never a sandboxed iframe")
            .And.NotContain("alert-box", "no baked-in shared alert surface")
            .And.NotContain("hype-train", "no baked-in shared hype-train surface")
            .And.NotContain(
                "postMessage",
                "the SDK talks to the hub directly, not via a host bridge"
            );
    }

    [Fact]
    public async Task The_audio_page_may_load_and_frame_the_youtube_player()
    {
        // Fillz, 2026-10-18: the CSP blocked https://www.youtube.com/iframe_api, so a YouTube request never played.
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?> { ["enableAudio"] = true })
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should()
            .MatchRegex("script-src [^;]*https://www\\.youtube\\.com")
            .And.MatchRegex("frame-src [^;]*https://www\\.youtube\\.com");
    }

    [Theory]
    [InlineData("audio")]
    [InlineData("tts_audio")]
    [InlineData("music_player")]
    public async Task The_system_audio_and_music_widgets_get_the_player_csp_without_enableAudio(
        string galleryKey
    )
    {
        // Stoney, 2026-10-18: the system TTS Audio widget has no enableAudio setting, so YouTube never played.
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?> { ["showIndicator"] = true }, galleryKey)
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should()
            .MatchRegex("script-src [^;]*https://www\\.youtube\\.com")
            .And.MatchRegex("script-src [^;]*https://sdk\\.scdn\\.co")
            .And.MatchRegex("frame-src [^;]*https://www\\.youtube\\.com")
            .And.MatchRegex("frame-src [^;]*https://sdk\\.scdn\\.co");
    }

    [Fact]
    public async Task The_music_player_widget_gets_the_player_csp_even_when_its_settings_are_empty()
    {
        // The Music Player is the page that hosts the YouTube and Spotify players now; a row with no saved
        // enableAudio must still be allowed to load them.
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?>(), "music_player")
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should()
            .MatchRegex("script-src [^;]*https://www\\.youtube\\.com")
            .And.MatchRegex("script-src [^;]*https://sdk\\.scdn\\.co")
            .And.MatchRegex("frame-src [^;]*https://www\\.youtube\\.com");
    }

    [Fact]
    public async Task The_media_share_page_may_frame_twitch_clips_and_youtube()
    {
        // Stoney, 2026-10-22: no Media Share item played and none could be replayed. The page embeds
        // https://clips.twitch.tv for a clip and loads the YouTube player for a video, and the strict CSP
        // (frame-src 'none') blocked both.
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?>(), "media_share")
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should()
            .MatchRegex("frame-src [^;]*https://clips\\.twitch\\.tv")
            .And.MatchRegex("frame-src [^;]*https://www\\.youtube\\.com")
            .And.MatchRegex("script-src [^;]*https://www\\.youtube\\.com");
    }

    [Fact]
    public async Task A_widget_that_plays_no_media_keeps_frames_blocked()
    {
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?>(), "alerts")
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should().Contain("frame-src 'none'").And.NotContain("clips.twitch.tv");
    }

    [Fact]
    public async Task The_music_player_page_sends_its_origin_as_the_referrer_so_youtube_embeds_play()
    {
        // qtkitte live, 2026-10-19: the site-wide no-referrer policy made every YouTube embed fail with
        // Error 153, so no YouTube request ever played. Cross-origin requests get the origin only, never the
        // token in the page address.
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?>(), "music_player")
        );

        await sut.Get(WidgetId.ToString(), Token, CancellationToken.None);

        sut.Response.Headers["Referrer-Policy"]
            .ToString()
            .Should()
            .Be("strict-origin-when-cross-origin");
    }

    [Fact]
    public async Task A_page_without_the_players_keeps_the_site_referrer_policy()
    {
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?>(), "chat_box")
        );

        await sut.Get(WidgetId.ToString(), Token, CancellationToken.None);

        sut.Response.Headers.ContainsKey("Referrer-Policy").Should().BeFalse();
    }

    [Fact]
    public async Task A_plain_user_widget_with_another_gallery_key_keeps_the_players_out()
    {
        OverlayHostController sut = WithManifest(
            VueEntry(new Dictionary<string, object?>(), "chat_box")
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should().NotContain("youtube.com").And.NotContain("sdk.scdn.co");
    }

    [Fact]
    public async Task A_widget_without_audio_keeps_youtube_out()
    {
        OverlayHostController sut = WithManifest(VueEntry(new Dictionary<string, object?>()));

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should().NotContain("youtube.com");
    }

    [Fact]
    public async Task Missing_token_serves_a_placeholder_not_a_widget()
    {
        OverlayHostController sut = WithManifest();

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), token: null, CancellationToken.None)
        );

        html.Should()
            .NotContain("/overlay/sdk.js")
            .And.NotContain("id=\"app\"")
            .And.Contain("token", "the placeholder explains the missing token");
    }

    [Fact]
    public async Task Unknown_or_disabled_widget_serves_a_placeholder()
    {
        // Manifest resolves (valid token) but lists no widget with this id.
        OverlayHostController sut = WithManifest();

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should().NotContain("/overlay/sdk.js").And.NotContain($"bundle/{WidgetId}");
    }

    [Fact]
    public async Task Serves_a_strict_csp_whose_nonce_gates_the_only_inline_script()
    {
        OverlayHostController sut = WithManifest(VueEntry(new()));

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        // A CSP is present and strict: default-src none, no eval, and script-src is 'self' + a nonce — never
        // 'unsafe-inline'. This is what stops an onerror=/inline <script> injected via a v-html chat fragment from
        // ever executing, regardless of whether the fragment was sanitised upstream.
        html.Should()
            .Contain("http-equiv=\"Content-Security-Policy\"")
            .And.Contain("default-src 'none'")
            .And.Contain("object-src 'none'")
            .And.Contain("script-src 'self' 'nonce-")
            .And.NotContain("unsafe-eval");

        // The ONE legitimate inline script (the injected config) carries that exact nonce, so it runs while any
        // later-injected inline script does not.
        Match match = Regex.Match(html, "script-src 'self' 'nonce-([A-Za-z0-9+/=]+)'");
        match.Success.Should().BeTrue("the script-src must pin a nonce");
        string nonce = match.Groups[1].Value;
        html.Should()
            .Contain(
                $"<script nonce=\"{nonce}\">",
                "the config block is the nonce'd inline script"
            );
    }

    [Fact]
    public async Task Injected_settings_cannot_break_out_of_the_script()
    {
        OverlayHostController sut = WithManifest(
            VueEntry(new() { ["evil"] = "</script><script>alert(1)</script>" })
        );

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should()
            .NotContain(
                "</script><script>alert",
                "a raw </script></script><script> in a setting would break out of the injected block"
            )
            .And.NotContain(
                "<script>alert(1)",
                "the value's markup is neutralized (HTML-safe JSON encoder), not left as live tags"
            )
            .And.Contain("alert(1)", "the setting value itself is preserved, just escaped");
    }

    private const string ConfigMarker = "<script>";
    private const string SdkMarker = "<script src=\"/overlay/sdk.js";

    private static async Task<string> VanillaPage(string bundleHtml)
    {
        IWidgetService service = Substitute.For<IWidgetService>();
        OverlayWidgetEntry entry = new(
            WidgetId,
            "Plain",
            "vanilla",
            "unverified",
            $"/api/v1/overlay/bundle/{WidgetId}",
            "hash123",
            ["twitch.chat.message"],
            new()
        );
        service
            .GetOverlayManifestAsync(Token, Arg.Any<CancellationToken>())
            .Returns(Result<OverlayManifest>.Success(new(Guid.NewGuid(), "nonce", [entry])));
        service
            .GetOverlayBundleAsync(Token, WidgetId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result<OverlayBundle>.Success(new(bundleHtml, "vanilla", "hash123")));
        OverlayHostController sut = new(service);
        return await BodyOf(await sut.Get(WidgetId.ToString(), Token, CancellationToken.None));
    }

    [Fact]
    public async Task Vanilla_page_loads_config_and_sdk_before_a_script_in_head()
    {
        string html = await VanillaPage(
            "<!DOCTYPE html><html><head><script id=\"mine\">run()</script></head><body></body></html>"
        );

        int headEnd = html.IndexOf("<head>", StringComparison.Ordinal) + "<head>".Length;
        html.IndexOf(ConfigMarker, StringComparison.Ordinal)
            .Should()
            .Be(headEnd, "the config sits right after the opening head tag");
        int sdk = html.IndexOf(SdkMarker, StringComparison.Ordinal);
        sdk.Should().BeGreaterThan(headEnd);
        sdk.Should()
            .BeLessThan(
                html.IndexOf("<script id=\"mine\">", StringComparison.Ordinal),
                "the SDK runs before the widget's own head script"
            );
    }

    [Fact]
    public async Task Vanilla_page_matches_a_head_tag_with_attributes()
    {
        string html = await VanillaPage(
            "<!DOCTYPE html><html><HEAD lang=\"x\"><script id=\"mine\">run()</script></HEAD><body></body></html>"
        );

        const string Open = "<HEAD lang=\"x\">";
        html.IndexOf(ConfigMarker, StringComparison.Ordinal)
            .Should()
            .Be(html.IndexOf(Open, StringComparison.Ordinal) + Open.Length);
        html.IndexOf(SdkMarker, StringComparison.Ordinal)
            .Should()
            .BeLessThan(html.IndexOf("<script id=\"mine\">", StringComparison.Ordinal));
    }

    /// <summary>A source opened while its channel is deleted must load again by itself after a restore.</summary>
    [Fact]
    public async Task A_refused_address_looks_again_by_itself()
    {
        IWidgetService service = Substitute.For<IWidgetService>();
        service
            .GetOverlayManifestAsync(Token, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<OverlayManifest>("Refused.", "NOT_FOUND"));
        OverlayHostController sut = new(service)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };

        string html = await BodyOf(
            await sut.Get(WidgetId.ToString(), Token, CancellationToken.None)
        );

        html.Should().MatchRegex("<meta http-equiv=\"refresh\" content=\"\\d+\">");
    }

    [Fact]
    public async Task Vanilla_page_without_head_injects_right_after_an_attributed_body_tag()
    {
        string html = await VanillaPage(
            "<!DOCTYPE html><html><body class=\"x\"><script id=\"mine\">run()</script></body></html>"
        );

        const string Open = "<body class=\"x\">";
        html.Should().StartWith("<!DOCTYPE html>", "nothing lands before the doctype");
        html.IndexOf(ConfigMarker, StringComparison.Ordinal)
            .Should()
            .Be(html.IndexOf(Open, StringComparison.Ordinal) + Open.Length);
        html.IndexOf(SdkMarker, StringComparison.Ordinal)
            .Should()
            .BeLessThan(html.IndexOf("<script id=\"mine\">", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Vanilla_page_without_head_or_body_never_loads_before_the_doctype()
    {
        string html = await VanillaPage("<!DOCTYPE html><script id=\"mine\">run()</script>");

        const string Doctype = "<!DOCTYPE html>";
        html.Should().StartWith(Doctype);
        html.IndexOf(ConfigMarker, StringComparison.Ordinal).Should().Be(Doctype.Length);
        html.IndexOf(SdkMarker, StringComparison.Ordinal)
            .Should()
            .BeLessThan(html.IndexOf("<script id=\"mine\">", StringComparison.Ordinal));
    }
}
