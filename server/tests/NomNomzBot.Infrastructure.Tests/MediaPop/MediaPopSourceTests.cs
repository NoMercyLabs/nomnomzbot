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
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Assets.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.MediaPop;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.MediaPop;

/// <summary>
/// What the media pop widget may show: the link rules, the file read from a Klipy page (the tags below are copied
/// from the live page klipy.com/gifs/insane-insanity-1), and the channel's own uploaded assets.
/// </summary>
public sealed class MediaPopSourceTests
{
    private const string KlipyPage = "https://klipy.com/gifs/insane-insanity-1";
    private const string KlipyMp4 =
        "https://static2.klipy.com/ii/d7aec6f6f171607374b2065c836f92f4/52/0b/Z3C2L1DeotfSzDyKgme3.mp4";
    private const string KlipyGif =
        "https://static2.klipy.com/ii/d7aec6f6f171607374b2065c836f92f4/52/0b/dvVQMAby.gif";

    private const string KlipyHead = $$"""
        <html><head><title>KLIPY: Jim Carey&#x27;s Insane Courtroom Outburst GIF</title>
        <meta property="og:title" content="KLIPY: Jim Carey&#x27;s Insane Courtroom Outburst GIF – View &amp; Share"/>
        <meta property="og:image" content="https://static2.klipy.com/ii/d7aec6f6f171607374b2065c836f92f4/52/0b/QiLIulr8.webp"/>
        <meta property="og:image" content="{{KlipyGif}}"/>
        <meta property="og:video:url" content="{{KlipyMp4}}"/>
        <meta property="og:video:secure_url" content="{{KlipyMp4}}"/>
        <meta property="og:video:type" content="video/mp4"/>
        </head><body></body></html>
        """;

    private static readonly Guid Channel = Guid.Parse("0192c000-0000-7000-8000-00000000b001");

    // ── Link rules ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(KlipyMp4, MediaPopLinkKind.DirectFile)]
    [InlineData(KlipyGif, MediaPopLinkKind.DirectFile)]
    [InlineData("https://media.tenor.com/abc/jim.gif", MediaPopLinkKind.DirectFile)]
    [InlineData("https://media2.giphy.com/media/x/giphy.webp", MediaPopLinkKind.DirectFile)]
    [InlineData(KlipyPage, MediaPopLinkKind.KlipyPage)]
    [InlineData("https://www.klipy.com/gifs/insane-insanity-1/", MediaPopLinkKind.KlipyPage)]
    [InlineData("http://static2.klipy.com/a/b.mp4", MediaPopLinkKind.Refused)]
    [InlineData("https://evil.example/a.gif", MediaPopLinkKind.Refused)]
    [InlineData("https://static2.klipy.com/a/page", MediaPopLinkKind.Refused)]
    [InlineData("https://user:pw@static2.klipy.com/a/b.mp4", MediaPopLinkKind.Refused)]
    [InlineData("https://static2.klipy.com:8443/a/b.mp4", MediaPopLinkKind.Refused)]
    [InlineData("https://klipy.com/gifs/a/b/c", MediaPopLinkKind.Refused)]
    [InlineData("https://klipy.com.evil.example/gifs/a", MediaPopLinkKind.Refused)]
    [InlineData("javascript:alert(1)", MediaPopLinkKind.Refused)]
    [InlineData("", MediaPopLinkKind.Refused)]
    public void A_link_is_classified_by_host_scheme_and_shape(
        string link,
        MediaPopLinkKind expected
    ) => MediaPopSourcePolicy.Classify(link).Should().Be(expected);

    // ── The file a Klipy page shows ─────────────────────────────────────────────

    [Fact]
    public void The_clip_tag_wins_over_the_picture_tags()
    {
        OpenGraphPageReader.FileLinkOf(KlipyHead).Should().Be(KlipyMp4);
    }

    [Fact]
    public void A_page_with_only_pictures_gives_its_animated_gif_before_its_first_picture()
    {
        string head = KlipyHead.Replace("og:video", "og:ignored", StringComparison.Ordinal);

        OpenGraphPageReader.FileLinkOf(head).Should().Be(KlipyGif);
    }

    [Fact]
    public void A_page_with_no_media_tag_gives_nothing()
    {
        OpenGraphPageReader
            .FileLinkOf("<html><head><title>x</title></head></html>")
            .Should()
            .BeNull();
    }

    [Fact]
    public void An_html_entity_in_a_file_link_is_decoded()
    {
        OpenGraphPageReader
            .FileLinkOf(
                """<meta property="og:video" content="https://static.klipy.com/a.mp4?x=1&amp;y=2"/>"""
            )
            .Should()
            .Be("https://static.klipy.com/a.mp4?x=1&y=2");
    }

    // ── The service ─────────────────────────────────────────────────────────────

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
        : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static (
        MediaPopSourceService Service,
        StubHandler Handler,
        IChannelAssetService Assets
    ) Build(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        StubHandler handler = new(answer);
        IHttpClientFactory http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(MediaPopSourceService.HttpClientName)
            .Returns(_ => new HttpClient(handler));
        IChannelAssetService assets = Substitute.For<IChannelAssetService>();
        return (
            new(
                assets,
                http,
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MediaPopSourceService>.Instance
            ),
            handler,
            assets
        );
    }

    private static HttpResponseMessage Html(string html) =>
        new(HttpStatusCode.OK) { Content = new StringContent(html) };

    [Fact]
    public async Task A_klipy_page_resolves_to_its_clip_and_is_asked_as_a_link_preview_crawler()
    {
        (MediaPopSourceService service, StubHandler handler, IChannelAssetService _) = Build(_ =>
            Html(KlipyHead)
        );

        Result<MediaPopSource> source = await service.ResolveAsync(Channel, KlipyPage);

        source.IsSuccess.Should().BeTrue(source.ErrorMessage);
        source.Value.Should().Be(new MediaPopSource(KlipyMp4, "video"));
        handler.Requests.Should().ContainSingle();
        handler.Requests[0].RequestUri!.ToString().Should().Be(KlipyPage);
        handler.Requests[0].Headers.UserAgent.ToString().Should().Contain("Discordbot");
    }

    [Fact]
    public async Task A_page_is_read_once_and_the_answer_is_kept()
    {
        (MediaPopSourceService service, StubHandler handler, IChannelAssetService _) = Build(_ =>
            Html(KlipyHead)
        );

        await service.ResolveAsync(Channel, KlipyPage);
        Result<MediaPopSource> again = await service.ResolveAsync(Channel, KlipyPage);

        again.Value.Url.Should().Be(KlipyMp4);
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task A_page_that_answers_forbidden_fails_with_a_typed_code()
    {
        (MediaPopSourceService service, StubHandler _, IChannelAssetService _) = Build(_ =>
            new(HttpStatusCode.Forbidden)
        );

        Result<MediaPopSource> source = await service.ResolveAsync(Channel, KlipyPage);

        source.IsSuccess.Should().BeFalse();
        source.ErrorCode.Should().Be("MEDIA_POP_PAGE_UNREADABLE");
    }

    [Fact]
    public async Task A_page_that_names_a_file_on_another_host_is_refused()
    {
        string head = """<meta property="og:video" content="https://evil.example/steal.mp4"/>""";
        (MediaPopSourceService service, StubHandler _, IChannelAssetService _) = Build(_ =>
            Html(head)
        );

        Result<MediaPopSource> source = await service.ResolveAsync(Channel, KlipyPage);

        source.ErrorCode.Should().Be("MEDIA_POP_PAGE_UNREADABLE");
    }

    [Fact]
    public async Task A_refused_link_never_causes_a_request()
    {
        (MediaPopSourceService service, StubHandler handler, IChannelAssetService _) = Build(_ =>
            Html(KlipyHead)
        );

        Result<MediaPopSource> source = await service.ResolveAsync(
            Channel,
            "https://evil.example/a.gif"
        );

        source.ErrorCode.Should().Be("MEDIA_POP_LINK_REFUSED");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task An_uploaded_video_resolves_to_its_serving_link_with_kind_video()
    {
        (MediaPopSourceService service, StubHandler _, IChannelAssetService assets) = Build(_ =>
            Html("")
        );
        Guid id = Guid.CreateVersion7();
        assets
            .GetAsync(Channel, id, Arg.Any<CancellationToken>())
            .Returns(
                Result<ChannelAssetDto>.Success(
                    new(
                        id,
                        "jim",
                        "Jim",
                        "video",
                        "video/mp4",
                        1000,
                        DateTime.UtcNow,
                        $"/api/v1/assets/file/{Channel}/jim?v=1"
                    )
                )
            );

        Result<MediaPopSource> source = await service.ResolveAsync(Channel, id.ToString());

        source
            .Value.Should()
            .Be(new MediaPopSource($"/api/v1/assets/file/{Channel}/jim?v=1", "video"));
    }

    [Fact]
    public async Task An_uploaded_sound_is_not_a_picture_or_clip()
    {
        (MediaPopSourceService service, StubHandler _, IChannelAssetService assets) = Build(_ =>
            Html("")
        );
        Guid id = Guid.CreateVersion7();
        assets
            .GetAsync(Channel, id, Arg.Any<CancellationToken>())
            .Returns(
                Result<ChannelAssetDto>.Success(
                    new(id, "chime", "Chime", "audio", "audio/mpeg", 10, DateTime.UtcNow, "/x")
                )
            );

        Result<MediaPopSource> source = await service.ResolveAsync(Channel, id.ToString());

        source.ErrorCode.Should().Be("MEDIA_POP_ASSET_KIND");
    }

    [Fact]
    public async Task An_asset_of_another_channel_is_not_found()
    {
        (MediaPopSourceService service, StubHandler _, IChannelAssetService assets) = Build(_ =>
            Html("")
        );
        Guid id = Guid.CreateVersion7();
        assets
            .GetAsync(Channel, id, Arg.Any<CancellationToken>())
            .Returns(Result<ChannelAssetDto>.Failure("not found", "NOT_FOUND"));

        Result<MediaPopSource> source = await service.ResolveAsync(Channel, id.ToString());

        source.ErrorCode.Should().Be("MEDIA_POP_ASSET_NOT_FOUND");
    }
}
