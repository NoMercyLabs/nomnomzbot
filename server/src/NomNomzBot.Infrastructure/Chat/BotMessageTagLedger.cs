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

using System.Collections.Concurrent;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Contracts.Chat;

namespace NomNomzBot.Infrastructure.Chat;

/// <inheritdoc cref="IBotMessageTagLedger"/>
/// <remarks>
/// Singleton, like the other bot-send memories. The echo is the sent text plus the invisible markers and the
/// bot line prefix, or one word-wrapped chunk of it, so a tag matches when either text holds the other.
/// </remarks>
public sealed class BotMessageTagLedger(TimeProvider clock) : IBotMessageTagLedger
{
    /// <summary>The platform echoes a bot line back within seconds; a tag older than this is stale.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<Guid, List<Entry>> _byChannel = new();

    public void Tag(Guid broadcasterId, string text, BotMessageTag tag)
    {
        string normalized = Normalize(text);
        if (normalized.Length == 0)
            return;

        DateTimeOffset now = clock.GetUtcNow();
        List<Entry> entries = _byChannel.GetOrAdd(broadcasterId, _ => []);
        lock (entries)
        {
            entries.RemoveAll(entry => now - entry.TaggedAt > Lifetime);
            entries.Add(new(normalized, tag, now));
        }
    }

    public BotMessageTag? Find(Guid broadcasterId, string echoText)
    {
        // Only a line the bot stamped can be the bot's own: a viewer who types the same words gets no tag.
        if (!BotEmittedLine.IsMarked(echoText))
            return null;

        string echo = Normalize(echoText);
        if (echo.Length == 0 || !_byChannel.TryGetValue(broadcasterId, out List<Entry>? entries))
            return null;

        DateTimeOffset now = clock.GetUtcNow();
        lock (entries)
            return entries
                .Where(entry => now - entry.TaggedAt <= Lifetime)
                .LastOrDefault(entry =>
                    echo.Contains(entry.Text, StringComparison.Ordinal)
                    || entry.Text.Contains(echo, StringComparison.Ordinal)
                )
                ?.Tag;
    }

    private static string Normalize(string text) =>
        text.Replace(BotEmittedLine.Marker, string.Empty, StringComparison.Ordinal)
            .Replace(OutboundChatShaper.VariationMarker, string.Empty, StringComparison.Ordinal)
            .Trim();

    private sealed record Entry(string Text, BotMessageTag Tag, DateTimeOffset TaggedAt);
}
