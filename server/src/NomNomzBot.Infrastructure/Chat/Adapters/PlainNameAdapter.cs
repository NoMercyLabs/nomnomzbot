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
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat.Adapters;

/// <summary>
/// Pipeline step 65 (chat-decoration spec §3.1): a word that is the name of someone who chatted lately becomes a
/// mention in that person's color, with or without the @ (Stoney, 2026-12-27: "colors need to apply with and without
/// the @"). It runs after the emote steps, so a word that is an emote stays an emote. The text stays as it was typed.
/// </summary>
public sealed partial class PlainNameAdapter(IChatterNameMemory names) : IChatDecorationAdapter
{
    public int Order => 65;

    public bool AppliesTo(ChatDecorationContext context) =>
        !HoldsHtml(context)
        && context.Fragments.Any(fragment => NameWord().IsMatch(TextOf(fragment)));

    /// <summary>A name inside posted html can stand in an attribute, and cutting there breaks the tag.</summary>
    private static bool HoldsHtml(ChatDecorationContext context) =>
        context.SenderMayRenderHtml
        && context.Fragments.Any(fragment => TextOf(fragment).Contains('<'));

    public async Task DecorateAsync(ChatDecorationContext context, CancellationToken ct = default)
    {
        IReadOnlyDictionary<string, KnownChatter> known = await names.GetAsync(
            context.BroadcasterId,
            ct
        );

        List<ChatMessageFragment> named = new(context.Fragments.Count);
        foreach (ChatMessageFragment fragment in context.Fragments)
        {
            Match word = NameWord().Match(TextOf(fragment));
            if (
                !word.Success
                || !known.TryGetValue(word.Groups["name"].Value, out KnownChatter? chatter)
            )
            {
                named.Add(fragment);
                continue;
            }

            AddText(named, word.Groups["before"].Value);
            named.Add(
                new()
                {
                    Type = "mention",
                    Text = word.Groups["at"].Value + word.Groups["name"].Value,
                    MentionUserId = chatter.UserId,
                    MentionUserLogin = chatter.Login,
                    MentionUserName = chatter.DisplayName,
                    MentionColorHex = chatter.ColorHex,
                }
            );
            AddText(named, word.Groups["after"].Value);
        }

        context.Fragments.Clear();
        context.Fragments.AddRange(named);
    }

    private static string TextOf(ChatMessageFragment fragment) =>
        fragment.Type == "text" ? fragment.Text : string.Empty;

    private static void AddText(List<ChatMessageFragment> fragments, string text)
    {
        if (text.Length > 0)
            fragments.Add(new() { Type = "text", Text = text });
    }

    /// <summary>One word with the marks around it: <c>(name)</c>, <c>name!</c>, <c>name's</c>. A web address, a
    /// command and a word with a mark inside it do not match.</summary>
    [GeneratedRegex(
        """^(?<before>["'(\[]*)(?<at>@?)(?<name>[\p{L}\p{N}_]{3,})(?<after>(?:['’]s)?[^\p{L}\p{N}_]*)$"""
    )]
    private static partial Regex NameWord();
}
