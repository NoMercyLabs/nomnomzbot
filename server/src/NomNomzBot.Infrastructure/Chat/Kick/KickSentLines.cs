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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.Kick;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>
/// The lines the bot sent to Kick, so the webhook that brings a line back is known as the bot's own. Kick tells
/// the message id only in the answer to the send, and the webhook can be faster than that answer: a line with
/// the text of a send still under way waits for the answer. The id decides, so a person who types the same text
/// as the bot is still a person. Singleton, because the send and the webhook run in different scopes.
/// </summary>
public sealed class KickSentLines(TimeProvider clock)
{
    /// <summary>How long a sent line is remembered by its id.</summary>
    public static readonly TimeSpan IdLifetime = TimeSpan.FromMinutes(10);

    /// <summary>How long a send without an answer keeps its text: Kick may have posted the line.</summary>
    public static readonly TimeSpan LostTextLifetime = TimeSpan.FromMinutes(1);

    /// <summary>How long a webhook waits for the answer to a send with the same text.</summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<Guid, List<KickSend>> _byChannel = new();

    /// <summary>Call before the request leaves; dispose after its answer.</summary>
    public KickSend Begin(Guid channelId, string text, KickChatSender sender)
    {
        KickSend send = new(clock, Normalize(text), sender);
        List<KickSend> sends = _byChannel.GetOrAdd(channelId, _ => []);
        lock (sends)
        {
            sends.RemoveAll(HasExpired);
            sends.Add(send);
        }
        return send;
    }

    /// <summary>The bot's send that made this line, or null when somebody else wrote it.</summary>
    public async Task<KickSentLine?> FindAsync(
        Guid channelId,
        string messageId,
        string text,
        CancellationToken ct
    )
    {
        if (!_byChannel.TryGetValue(channelId, out List<KickSend>? sends))
            return null;

        string normalized = Normalize(text);
        KickSend[] sameText;
        lock (sends)
        {
            if (ById(sends, messageId) is { } known)
                return new(known.Sender, MatchedById: true);

            sameText = [.. sends.Where(send => send.Text == normalized)];
        }

        try
        {
            await Task.WhenAll(sameText.Select(send => send.Answered))
                .WaitAsync(AnswerWait, clock, ct);
        }
        catch (TimeoutException)
        {
            return new(sameText[0].Sender, MatchedById: false);
        }

        if (ById(sameText, messageId) is { } answered)
            return new(answered.Sender, MatchedById: true);

        KickSend? lost = sameText.FirstOrDefault(send =>
            send.IsLost && clock.GetUtcNow() - send.EndedAt <= LostTextLifetime
        );
        return lost is null ? null : new(lost.Sender, MatchedById: false);
    }

    private static KickSend? ById(IEnumerable<KickSend> sends, string messageId) =>
        sends.FirstOrDefault(send =>
            string.Equals(send.MessageId, messageId, StringComparison.OrdinalIgnoreCase)
        );

    private bool HasExpired(KickSend send) =>
        send.Answered.IsCompleted && clock.GetUtcNow() - send.EndedAt > IdLifetime;

    private static string Normalize(string text) => BotEmittedLine.Clean(text).Trim();
}
