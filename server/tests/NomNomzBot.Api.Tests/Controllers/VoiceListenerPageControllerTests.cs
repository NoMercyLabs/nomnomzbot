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

namespace NomNomzBot.Api.Tests.Controllers;

public sealed class VoiceListenerPageControllerTests
{
    [Fact]
    public void Get_AllowsOnlyItsNonceBearingInlineScript()
    {
        (VoiceListenerPageController firstController, DefaultHttpContext firstContext) =
            CreateController();
        (VoiceListenerPageController secondController, DefaultHttpContext secondContext) =
            CreateController();

        ContentResult first = firstController
            .Get("listener-token")
            .Should()
            .BeOfType<ContentResult>()
            .Subject;
        secondController.Get("listener-token");

        string firstPolicy = firstContext.Response.Headers["Content-Security-Policy"].ToString();
        string secondPolicy = secondContext.Response.Headers["Content-Security-Policy"].ToString();
        string firstNonce = ExtractNonce(firstPolicy);
        string secondNonce = ExtractNonce(secondPolicy);

        firstNonce.Should().NotBeNullOrEmpty();
        DirectiveOf(firstPolicy, "script-src")
            .Should()
            .NotContain(
                "'unsafe-inline'",
                "inline JavaScript should be limited to the generated nonce"
            );
        first.Content.Should().Contain($"<script nonce=\"{firstNonce}\">");
        secondNonce
            .Should()
            .NotBe(firstNonce, "a fresh nonce must be generated for every response");
    }

    [Fact]
    public void Get_ForbidsFramingSoTheListenerTokenCannotBeClickjacked()
    {
        (VoiceListenerPageController controller, DefaultHttpContext context) = CreateController();

        controller.Get("listener-token");

        string policy = context.Response.Headers["Content-Security-Policy"].ToString();
        DirectiveOf(policy, "frame-ancestors").Should().Be("frame-ancestors 'none'");
    }

    [Fact]
    public void Get_ReGrantsTheMicrophoneTheBaselineHeadersSwitchOff()
    {
        (VoiceListenerPageController controller, DefaultHttpContext context) = CreateController();
        context.Response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";

        controller.Get("listener-token");

        string policy = context.Response.Headers["Permissions-Policy"].ToString();
        policy.Should().Contain("microphone=(self)", "speech recognition cannot start without it");
        policy.Should().Contain("geolocation=()").And.Contain("camera=()");
    }

    [Theory]
    [InlineData("no-speech")]
    [InlineData("audio-capture")]
    [InlineData("network")]
    [InlineData("not-allowed")]
    public void Get_NamesEveryRecognitionErrorKindOnThePage(string kind)
    {
        (VoiceListenerPageController controller, _) = CreateController();

        string html = ((ContentResult)controller.Get("listener-token")).Content!;

        html.Should().Contain($"\"{kind}\":", "the onerror handler must explain this error kind");
        html.Should().Contain("showError(event.error)");
    }

    [Fact]
    public void Get_ShowsHeardChunksAndTheMatchReportFromTheServer()
    {
        (VoiceListenerPageController controller, _) = CreateController();

        string html = ((ContentResult)controller.Get("listener-token")).Content!;

        html.Should()
            .Contain("id=\"heard\"", "final chunks are listed so the streamer sees what it heard");
        html.Should().Contain("result.fired", "the report response says whether a trigger matched");
        html.Should().Contain("result.word");
        html.Should().NotContain("(waiting for speech)");
    }

    [Fact]
    public void Get_BacksOffRestartsAfterRepeatedNetworkErrors()
    {
        (VoiceListenerPageController controller, _) = CreateController();

        string html = ((ContentResult)controller.Get("listener-token")).Content!;

        html.Should().Contain("restartDelay()");
    }

    [Fact]
    public void Get_SaysWhatHappensToEveryPhraseTheListenerHears()
    {
        (VoiceListenerPageController controller, _) = CreateController();

        string html = ((ContentResult)controller.Get("listener-token")).Content!;

        html.Should().NotContain("Nothing you say is sent anywhere");
        html.Should().Contain("every phrase it hears, not only your trigger words");
        html.Should().Contain("While you are live, it keeps them as the transcript of that stream");
        html.Should().Contain("Live or not, it also records them in its event history");
        html.Should().Contain("It does not delete either one on its own");
        html.Should().Contain("your overlays, and to the apps and webhooks you set up");
    }

    private static (
        VoiceListenerPageController Controller,
        DefaultHttpContext Context
    ) CreateController()
    {
        DefaultHttpContext context = new();
        VoiceListenerPageController controller = new()
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };
        return (controller, context);
    }

    private static string ExtractNonce(string policy)
    {
        Match match = Regex.Match(policy, "script-src 'self' 'nonce-([^']+)'");
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string DirectiveOf(string policy, string name) =>
        policy
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Single(directive => directive.StartsWith($"{name} ", StringComparison.Ordinal));
}
