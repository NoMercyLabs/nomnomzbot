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

using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat.Adapters;

/// <summary>
/// Pipeline step 95, after <see cref="HtmlFragmentAdapter"/>: an <c>img</c> whose address is a GIF page (Tenor,
/// Giphy) is HTML, not a picture, so it would draw as a broken image. The page's own media address, read through
/// <see cref="ILinkPreviewService"/> (the same SSRF-hardened, cached fetch the link previews use), replaces it when it
/// passes the image allow-list. When the page cannot be resolved the img goes and its address stays as a link, or as
/// plain text for a sender who may not link there. The fetch is capped, so a slow page cannot hold up the chat line.
/// </summary>
public sealed class GifPageImageAdapter(ILinkPreviewService previews) : IChatDecorationAdapter
{
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(3);

    public int Order => 95;

    public bool AppliesTo(ChatDecorationContext context) =>
        context.Fragments.Any(fragment =>
            fragment is { Type: "html" } && HasPageImage(fragment.Text)
        );

    public async Task DecorateAsync(ChatDecorationContext context, CancellationToken ct = default)
    {
        Predicate<string> linkRule = HtmlFragmentAdapter.LinkRule(context);

        for (int index = 0; index < context.Fragments.Count; index++)
        {
            ChatMessageFragment fragment = context.Fragments[index];
            if (fragment.Type != "html" || !HasPageImage(fragment.Text))
                continue;

            context.Fragments[index] = fragment with
            {
                Text = await ReplacePageImagesAsync(fragment.Text, linkRule, ct),
            };
        }
    }

    private static bool HasPageImage(string html) =>
        html.Contains("<img", StringComparison.OrdinalIgnoreCase)
        && PageImages(new HtmlParser().ParseDocument(html)).Count > 0;

    private static List<(IHtmlImageElement Image, Uri Page)> PageImages(IHtmlDocument document)
    {
        List<(IHtmlImageElement Image, Uri Page)> found = [];
        foreach (IHtmlImageElement image in document.Images)
            if (GifPageAddress.TryParse(image.GetAttribute("src"), out Uri? page))
                found.Add((image, page));

        return found;
    }

    private async Task<string> ReplacePageImagesAsync(
        string html,
        Predicate<string> linkRule,
        CancellationToken ct
    )
    {
        IHtmlDocument document = new HtmlParser().ParseDocument(html);

        foreach ((IHtmlImageElement image, Uri page) in PageImages(document))
        {
            string? media = await ResolveMediaAsync(page, ct);
            if (media is null)
            {
                image.Replace(AddressNode(document, page, linkRule));
                continue;
            }

            image.SetAttribute("src", media);
            image.RemoveAttribute("srcset");
        }

        return ChatHtmlSanitizer.Sanitize(document.Body?.InnerHtml ?? html, linkRule);
    }

    // The page's media address, or null when the page cannot be read, names no media, or names one the image
    // allow-list refuses (another host, plain http, or yet another page).
    private async Task<string?> ResolveMediaAsync(Uri page, CancellationToken ct)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(FetchTimeout);

        try
        {
            Result<LinkPreview?> preview = await previews.FetchAsync(page, timeout.Token);
            string? media = preview switch
            {
                { IsSuccess: true, Value: { } found } => found.ImageUrl,
                _ => null,
            };

            bool usable =
                ChatHtmlSanitizer.IsAllowedImageSource(media)
                && !GifPageAddress.TryParse(media, out Uri? _);

            return usable switch
            {
                true => media,
                false => null,
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    // The address the chatter wrote, kept in the line: a link where the sender may link to its host, else plain text.
    private static INode AddressNode(IHtmlDocument document, Uri page, Predicate<string> linkRule)
    {
        if (!linkRule(page.Host))
            return document.CreateTextNode(page.AbsoluteUri);

        IElement link = document.CreateElement("a");
        link.SetAttribute("href", page.AbsoluteUri);
        link.TextContent = page.AbsoluteUri;
        return link;
    }
}
