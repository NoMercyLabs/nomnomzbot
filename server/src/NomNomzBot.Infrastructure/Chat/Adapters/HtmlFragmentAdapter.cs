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
using System.Text;
using System.Text.RegularExpressions;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat.Adapters;

/// <summary>
/// Pipeline step 90: renders the inline HTML of a sender with standing (a subscriber-and-above badge, or the permittable
/// <c>chat:html:render</c> capability) as a sanitised <c>html</c> fragment (the legacy
/// bot's chat-HTML behaviour). It is opt-in per channel (<c>use_chat_html</c>, default off) and gated on sender standing
/// (<see cref="ChatDecorationContext.SenderMayRenderHtml"/>). Running after <c>ImplodeTextAdapter</c> (step 80) — so
/// text runs are coalesced and emotes already resolved — it first looks for an HTML tag that <b>spans</b> several
/// fragments (e.g. <c>&lt;marquee&gt;</c> wrapping emotes): it collects the span, and when it contains at least one emote
/// it stitches the run into one HTML string (text kept raw, each emote emitted as an <c>&lt;img&gt;</c>). Otherwise it
/// converts each single <c>text</c> fragment that is real HTML on its own. Either way the built HTML passes through
/// <see cref="ChatHtmlSanitizer"/> before it becomes the fragment's text — nothing unsanitised is ever emitted.
/// </summary>
public sealed class HtmlFragmentAdapter : IChatDecorationAdapter
{
    public int Order => 90;

    public bool AppliesTo(ChatDecorationContext context) =>
        context.EnabledFeatures.Contains("use_chat_html")
        && context.SenderMayRenderHtml
        && context.Fragments.Any(LooksLikeHtml);

    /// <summary>A text fragment that carries at least one tag-shaped run — the trigger the orchestrator also uses before it resolves standing.</summary>
    internal static bool LooksLikeHtml(ChatMessageFragment fragment) =>
        fragment.Type == "text" && fragment.Text.Contains('<') && fragment.Text.Contains('>');

    public Task DecorateAsync(ChatDecorationContext context, CancellationToken ct = default)
    {
        // A span crossing fragments (text + emotes) takes precedence and rebuilds the whole list; only if none is found
        // do we fall back to converting standalone HTML text fragments — mirrors the legacy two-phase order.
        if (TryReplaceMultiFragmentSpan(context))
            return Task.CompletedTask;

        ConvertStandaloneHtmlFragments(context);
        return Task.CompletedTask;
    }

    // Rebuilds the fragment list, collapsing each opening-tag..closing-tag span that carries an emote into one sanitised
    // html fragment. Returns false (leaving the list untouched) when no such span exists.
    private static bool TryReplaceMultiFragmentSpan(ChatDecorationContext context)
    {
        List<ChatMessageFragment> fragments = context.Fragments;
        List<ChatMessageFragment> rebuilt = new(fragments.Count);
        bool anySpan = false;
        int i = 0;

        while (i < fragments.Count)
        {
            ChatMessageFragment fragment = fragments[i];

            if (fragment.Type != "text" || !HasOpeningHtmlTag(fragment.Text))
            {
                rebuilt.Add(fragment);
                i++;
                continue;
            }

            (List<ChatMessageFragment> span, int nextIndex) = CollectHtmlSpan(fragments, i);

            if (!span.Any(candidate => candidate is { Type: "emote", Emote: not null }))
            {
                rebuilt.Add(fragment);
                i++;
                continue;
            }

            string sanitised = ChatHtmlSanitizer.Sanitize(
                BuildCombinedHtml(span),
                LinkRule(context)
            );
            rebuilt.Add(new() { Type = "html", Text = sanitised });
            anySpan = true;
            i = nextIndex;
        }

        if (!anySpan)
            return false;

        context.Fragments.Clear();
        context.Fragments.AddRange(rebuilt);
        return true;
    }

    // Collects fragments from the opening-tag fragment forward until every tag opened in the span is closed again
    // (or to the end if none does), so a frame of several marquees stays one span. Returns the span plus the index of
    // the first fragment after it.
    private static (List<ChatMessageFragment> Span, int NextIndex) CollectHtmlSpan(
        List<ChatMessageFragment> fragments,
        int startIndex
    )
    {
        List<ChatMessageFragment> span = [fragments[startIndex]];
        int depth = TagDepthDelta(fragments[startIndex].Text);
        int j = startIndex + 1;

        while (j < fragments.Count && depth > 0)
        {
            span.Add(fragments[j]);
            if (fragments[j].Type == "text")
                depth += TagDepthDelta(fragments[j].Text);
            j++;
        }

        return (span, j);
    }

    private static readonly HashSet<string> VoidTags =
    [
        "br",
        "hr",
        "img",
        "wbr",
        "col",
        "source",
        "track",
    ];

    private static readonly Regex TagPattern = new(
        @"<(/?)([a-zA-Z][a-zA-Z0-9]*)[^>]*?(/?)>",
        RegexOptions.Compiled
    );

    // Opening tags minus closing tags in the text; void and self-closed tags do not count. A fragment that only
    // closes (a stray "</b>") still counts as one close, as before.
    private static int TagDepthDelta(string text)
    {
        int delta = 0;
        foreach (Match match in TagPattern.Matches(text))
        {
            if (match.Groups[1].Value.Length > 0)
                delta--;
            else if (
                match.Groups[3].Value.Length == 0
                && !VoidTags.Contains(match.Groups[2].Value.ToLowerInvariant())
            )
                delta++;
        }

        return delta;
    }

    // Concatenates a span into one HTML string: text kept verbatim (it carries the tags), each emote emitted as an <img>
    // to its best-scale url with an HTML-encoded alt; an emote with no url degrades to its encoded code (never a raw tag).
    private static string BuildCombinedHtml(IReadOnlyList<ChatMessageFragment> span)
    {
        StringBuilder html = new();

        foreach (ChatMessageFragment fragment in span)
        {
            if (fragment.Type != "emote" || fragment.Emote is null)
            {
                html.Append(fragment.Text);
                continue;
            }

            string? url = ResolveEmoteUrl(fragment.Emote);
            if (url is null)
            {
                html.Append(WebUtility.HtmlEncode(fragment.Text));
                continue;
            }

            html.Append("<img src=\"")
                .Append(url)
                .Append("\" alt=\"")
                .Append(WebUtility.HtmlEncode(fragment.Text))
                .Append("\" class=\"emote\" />");
        }

        return html.ToString();
    }

    // Replaces, in place, each standalone text fragment that is real HTML with its sanitised html fragment.
    private static void ConvertStandaloneHtmlFragments(ChatDecorationContext context)
    {
        for (int i = 0; i < context.Fragments.Count; i++)
        {
            ChatMessageFragment fragment = context.Fragments[i];
            if (fragment.Type != "text" || !IsRealHtml(fragment.Text))
                continue;

            context.Fragments[i] = new()
            {
                Type = "html",
                Text = ChatHtmlSanitizer.Sanitize(fragment.Text, LinkRule(context)),
            };
        }
    }

    // Which link hosts survive: any host for a sender who may link anywhere, otherwise only the channel's allowlist.
    internal static Predicate<string> LinkRule(ChatDecorationContext context) =>
        context.SenderMayLinkExternally ? _ => true : context.LinkAllowlist.AllowsHost;

    // Best-scale emote url: prefer 3x, then 2x, then 1x; null when the emote carries no url at all.
    private static string? ResolveEmoteUrl(ChatEmote emote)
    {
        if (emote.Urls.TryGetValue("3", out string? url3))
            return url3;
        if (emote.Urls.TryGetValue("2", out string? url2))
            return url2;
        if (emote.Urls.TryGetValue("1", out string? url1))
            return url1;
        return null;
    }

    // Real HTML (not stray angle-brackets in prose/maths): contains both brackets AND an actual opening or closing tag.
    private static bool IsRealHtml(string text) =>
        text.Contains('<')
        && text.Contains('>')
        && (HasOpeningHtmlTag(text) || HasClosingHtmlTag(text));

    // An opening tag is a '<' followed (past any leading '/' or '!') by a letter — distinguishes "<b" / "</b" from "1 < 2".
    private static bool HasOpeningHtmlTag(string text)
    {
        int index = text.IndexOf('<');
        if (index < 0)
            return false;

        for (int i = index + 1; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsLetter(c))
                return true;
            if (c == '/' || c == '!')
                continue;
            break;
        }

        return false;
    }

    // A closing tag is a "</" that is later terminated by a '>' with at least one character of tag name between them.
    private static bool HasClosingHtmlTag(string text)
    {
        int open = text.IndexOf("</", StringComparison.Ordinal);
        if (open < 0)
            return false;

        int close = text.IndexOf('>', open);
        return close > open + 2;
    }
}
