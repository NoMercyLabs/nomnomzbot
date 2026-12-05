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

using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using NomNomzBot.Api.Configuration;
using NomNomzBot.Api.Middleware;

namespace NomNomzBot.Api.Tests.Middleware;

/// <summary>
/// The old iframe code editor page is retired: the dashboard opens its own editor. Only the widget preview
/// frame is still served under <c>/editor</c>, and it carries the editor policy without the CDN hosts the old
/// page imported from. Runs the real security headers and the real <c>Assets/editor</c> folder.
/// </summary>
public sealed class EditorPreviewFrameOnlyTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        _app = builder.Build();
        _app.UseMiddleware<SecurityHeadersMiddleware>();
        _app.UseEditorStaticFiles(Path.Combine(AppContext.BaseDirectory, "Assets", "editor"));
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Theory]
    [InlineData("/editor/")]
    [InlineData("/editor/index.html")]
    [InlineData("/editor/editor.js")]
    public async Task The_old_editor_page_and_its_scripts_are_a_404(string address)
    {
        HttpResponseMessage response = await _client.GetAsync(address);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_preview_frame_is_served_with_an_editor_policy_that_names_no_cdn()
    {
        HttpResponseMessage response = await _client.GetAsync("/editor/preview-frame.html");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.Should().Contain("script-src 'self' 'unsafe-inline'");
        policy.Should().NotContain("esm.sh");
        policy.Should().NotContain("cdn.jsdelivr.net");
    }

    [Fact]
    public async Task The_preview_frame_script_is_still_served()
    {
        HttpResponseMessage response = await _client.GetAsync("/editor/preview-frame.js");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
