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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Platform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Adapters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves an <c>img</c> in chat HTML that points at a GIF page (Tenor, Giphy) never reaches the screen as a broken
/// image: the page's own media address replaces it when that address passes the image allow-list, otherwise the img
/// goes and the address stays as a link. Every outside fetch is a stand-in; no test calls Tenor or Giphy.
/// </summary>
public sealed class GifPageImageAdapterTests
{
    private const string TenorPage =
        "https://tenor.com/ca/view/linus-snoppy-dance-towel-cute-gif-15941463361413056596";
    private const string TenorMedia = "https://media.tenor.com/abc123/linus-snoppy.gif";
    private const string GiphyPage = "https://giphy.com/gifs/cat-dance-l0HlBO7eyXzSZkJri";
    private const string GiphyMedia = "https://media.giphy.com/media/l0HlBO7eyXzSZkJri/giphy.gif";

    // Stoney, 2026-12-27: the message a viewer typed, whose img kept the page address and showed nothing.
    private const string KlipyPage = "https://klipy.com/gifs/coming-to-america-arseniohall-2";
    private const string KlipyMedia =
        "https://static2.klipy.com/ii/935d7ab9d8c6202580a668421940ec81/ce/b7/G3kzNLoX.webp";

    private static string Img(string source) => $"<img src=\"{source}\" />";

    private static ILinkPreviewService PreviewServing(string page, LinkPreview? preview)
    {
        ILinkPreviewService service = Substitute.For<ILinkPreviewService>();
        service
            .FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Success(preview)));
        service
            .FetchAsync(Arg.Is<Uri>(url => url.AbsoluteUri != new Uri(page).AbsoluteUri))
            .Returns(Task.FromResult(Result.Success<LinkPreview?>(null)));
        return service;
    }

    private static ILinkPreviewService PreviewFailing()
    {
        ILinkPreviewService service = Substitute.For<ILinkPreviewService>();
        service
            .FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Failure<LinkPreview?>("fetch failed")));
        return service;
    }

    private static LinkPreview PageNaming(string host, string? image) =>
        new(host, "A gif", null, image);

    private static ChatDecorationContext HtmlContext(string html, bool mayLinkExternally) =>
        new()
        {
            SenderMayLinkExternally = mayLinkExternally,
            Fragments = [new() { Type = "html", Text = html }],
        };

    private static string OnlyHtml(ChatDecorationContext context) =>
        context.Fragments.Should().ContainSingle().Subject.Text;

    private static ChatMessageDecorator Decorator(ILinkPreviewService previews)
    {
        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .GetFeaturesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new List<FeatureStatusDto>
                    {
                        new("use_chat_html", "Chat HTML", "Inline HTML", true, null, []),
                    }
                )
            );
        return new(
            [new HtmlFragmentAdapter(), new GifPageImageAdapter(previews)],
            features,
            ChatTestSets.Over(Substitute.For<ICacheService>()),
            Substitute.For<IUserService>(),
            Substitute.For<IRoleResolver>(),
            Substitute.For<IChatLinkAllowlist>(),
            NullLogger<ChatMessageDecorator>.Instance
        );
    }

    private static ChatMessageReceivedEvent ModeratorMessage(string text) =>
        new()
        {
            BroadcasterId = Guid.NewGuid(),
            MessageId = "msg-1",
            TwitchBroadcasterId = "chan-1",
            UserId = "viewer-1",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = text,
            Fragments = [new() { Type = "text", Text = text }],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = true,
            IsBroadcaster = false,
        };

    [Fact]
    public async Task The_stored_tenor_message_comes_out_with_the_media_address_as_its_source()
    {
        ILinkPreviewService previews = PreviewServing(
            TenorPage,
            PageNaming("tenor.com", TenorMedia)
        );

        DecoratedChatMessage decorated = await Decorator(previews)
            .DecorateAsync(ModeratorMessage(Img(TenorPage)));

        ChatMessageFragment fragment = decorated.Fragments.Should().ContainSingle().Subject;
        fragment.Type.Should().Be("html");
        fragment.Text.Should().Contain($"src=\"{TenorMedia}\"");
        fragment.Text.Should().NotContain("/view/");
    }

    [Fact]
    public async Task Live_and_history_decorate_the_same_stored_message_to_the_same_html()
    {
        ChatMessageDecorator decorator = Decorator(
            PreviewServing(TenorPage, PageNaming("tenor.com", TenorMedia))
        );

        DecoratedChatMessage live = await decorator.DecorateAsync(ModeratorMessage(Img(TenorPage)));
        DecoratedChatMessage history = await decorator.DecorateAsync(
            ModeratorMessage(Img(TenorPage))
        );

        history
            .Fragments.Select(fragment => fragment.Text)
            .Should()
            .Equal(live.Fragments.Select(fragment => fragment.Text));
    }

    [Fact]
    public async Task A_klipy_page_resolves_to_its_media_file()
    {
        ChatDecorationContext context = HtmlContext(Img(KlipyPage), mayLinkExternally: true);

        await new GifPageImageAdapter(
            PreviewServing(KlipyPage, PageNaming("klipy.com", KlipyMedia))
        ).DecorateAsync(context);

        OnlyHtml(context).Should().Contain($"src=\"{KlipyMedia}\"");
    }

    [Fact]
    public async Task A_giphy_page_resolves_to_its_media_file()
    {
        ChatDecorationContext context = HtmlContext(Img(GiphyPage), mayLinkExternally: true);

        await new GifPageImageAdapter(
            PreviewServing(GiphyPage, PageNaming("giphy.com", GiphyMedia))
        ).DecorateAsync(context);

        OnlyHtml(context).Should().Contain($"src=\"{GiphyMedia}\"");
    }

    [Fact]
    public async Task A_page_with_no_media_becomes_a_link_and_no_img()
    {
        ChatDecorationContext context = HtmlContext(Img(TenorPage), mayLinkExternally: true);

        await new GifPageImageAdapter(
            PreviewServing(TenorPage, PageNaming("tenor.com", image: null))
        ).DecorateAsync(context);

        string html = OnlyHtml(context);
        html.Should().NotContain("<img");
        html.Should().Contain($"href=\"{TenorPage}\"");
    }

    [Fact]
    public async Task A_failed_fetch_becomes_a_link_and_no_img()
    {
        ChatDecorationContext context = HtmlContext(Img(TenorPage), mayLinkExternally: true);

        await new GifPageImageAdapter(PreviewFailing()).DecorateAsync(context);

        string html = OnlyHtml(context);
        html.Should().NotContain("<img");
        html.Should().Contain($"href=\"{TenorPage}\"");
    }

    [Theory]
    [InlineData("https://evil.example/pic.gif")]
    [InlineData("http://media.tenor.com/abc123/linus-snoppy.gif")]
    [InlineData("https://tenor.com.evil.example/pic.gif")]
    public async Task A_resolved_address_off_the_allow_list_or_off_https_is_refused(string resolved)
    {
        ChatDecorationContext context = HtmlContext(Img(TenorPage), mayLinkExternally: true);

        await new GifPageImageAdapter(
            PreviewServing(TenorPage, PageNaming("tenor.com", resolved))
        ).DecorateAsync(context);

        string html = OnlyHtml(context);
        html.Should().NotContain("<img");
        html.Should().NotContain(resolved);
        html.Should().Contain($"href=\"{TenorPage}\"");
    }

    [Fact]
    public async Task A_sender_without_link_rights_keeps_the_address_as_plain_text()
    {
        ChatDecorationContext context = HtmlContext(Img(TenorPage), mayLinkExternally: false);

        await new GifPageImageAdapter(PreviewFailing()).DecorateAsync(context);

        string html = OnlyHtml(context);
        html.Should().NotContain("<img");
        html.Should().NotContain("<a");
        html.Should().Contain(TenorPage);
    }

    [Theory]
    [InlineData(TenorMedia)]
    [InlineData(GiphyMedia)]
    public async Task A_direct_media_address_is_left_alone_and_nothing_is_fetched(string media)
    {
        ILinkPreviewService previews = PreviewFailing();
        ChatDecorationContext context = HtmlContext(Img(media), mayLinkExternally: true);

        GifPageImageAdapter adapter = new(previews);
        adapter.AppliesTo(context).Should().BeFalse();
        await adapter.DecorateAsync(context);

        OnlyHtml(context).Should().Be(Img(media));
        await previews.DidNotReceiveWithAnyArgs().FetchAsync(default!);
    }

    [Fact]
    public async Task Only_the_page_img_is_replaced_when_a_message_holds_a_page_and_an_emote_img()
    {
        string emote = Img("https://static-cdn.jtvnw.net/emoticons/v2/25/default/dark/3.0");
        ChatDecorationContext context = HtmlContext(
            emote + Img(TenorPage),
            mayLinkExternally: true
        );

        await new GifPageImageAdapter(
            PreviewServing(TenorPage, PageNaming("tenor.com", TenorMedia))
        ).DecorateAsync(context);

        string html = OnlyHtml(context);
        html.Should().Contain("static-cdn.jtvnw.net/emoticons/v2/25");
        html.Should().Contain($"src=\"{TenorMedia}\"");
    }
}
