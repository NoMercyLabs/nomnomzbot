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

using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Application.Contracts.Chat;

/// <summary>
/// The self-trigger guard (S009): decides, for one inbound chat line on one ingest, whether it is a line
/// the BOT ITSELF put in chat rather than a real chatter — so the three ingests (Twitch EventSub, Kick
/// webhook, YouTube poller) never hand a bot-authored line to <c>ChatMessageHandler</c> as a fresh command
/// trigger, but publish it as <c>BotChatLineReceivedEvent</c> for the chat history and the dashboard. This is
/// the only place that reads the mark. The sender decides, on the same provider as the inbound line:
///
/// 1. A bot account (the channel's custom bot, else that platform's shared bot): always the bot's line.
/// 2. An account the bot shares with a person (the channel's own account, or the shared bot in a channel with
///    a custom bot): the bot's line only when it carries the <see cref="BotEmittedLine"/> mark.
/// 3. Any other account: never the bot's line. Anybody can paste the mark, so it means nothing there; the line
///    goes on as typed, because the spam check must see its hidden characters.
/// </summary>
public interface IBotSelfEchoGuard
{
    /// <summary>
    /// True when the inbound line at (<paramref name="tenantId"/>, <paramref name="provider"/>) should be
    /// suppressed from triggering commands — it is the bot's own voice, not a chatter's.
    /// </summary>
    Task<bool> ShouldSuppressAsync(
        Guid tenantId,
        string provider,
        string senderId,
        string message,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Cache-invalidation seam for <see cref="IBotSelfEchoGuard"/>'s per-tenant bot-identity resolution — split
/// out so the scoped event handlers that react to a bot account or a Kick bot connection changing can evict the singleton guard's cache without depending on its full
/// (async, DB-touching) surface.
/// </summary>
public interface IBotIdentityCacheInvalidation
{
    /// <summary>Evicts one tenant's cached bot identity (a per-channel custom bot connected/disconnected).</summary>
    void InvalidateTenant(Guid tenantId);

    /// <summary>Evicts every tenant's cached bot identity (the shared platform bot connected/disconnected).</summary>
    void InvalidateAll();
}

/// <summary>
/// The content marker every bot-emitted chat line carries (D5's "user-defined line prefix" mechanism,
/// generalized to a fixed invisible marker): an <c>INVISIBLE SEPARATOR</c> (U+2063) that never renders, so a
/// bot-emitted line remains recognizable as the bot's own voice even when it rides the SAME account a human
/// also chats from (self-host, no dedicated bot connected). The send path stamps every outgoing line with it.
/// It is no proof on its own, since a viewer can paste it: ask <see cref="IBotSelfEchoGuard"/>.
/// </summary>
public static class BotEmittedLine
{
    public const string Marker = "⁣";

    /// <summary>A zero-width space the shaper adds to a repeated line, so a platform does not refuse it.</summary>
    public const string VariationMarker = "\u200B";

    /// <summary>Stamps outgoing bot text with the marker so any ingest that echoes it back recognizes it.</summary>
    public static string Stamp(string message) => Marker + message;

    /// <summary>True when the inbound text carries the bot-emitted marker anywhere in its content.</summary>
    public static bool IsMarked(string message) =>
        message.Contains(Marker, StringComparison.Ordinal);

    /// <summary>The text a reader sees: without the marks the send path added, so a copy of it pastes clean.</summary>
    public static string Clean(string message) =>
        message
            .Replace(Marker, string.Empty, StringComparison.Ordinal)
            .Replace(VariationMarker, string.Empty, StringComparison.Ordinal);

    /// <summary>The fragments a reader sees; one that held only a mark is left out.</summary>
    public static IReadOnlyList<ChatMessageFragment> Clean(
        IReadOnlyList<ChatMessageFragment> fragments
    ) =>
        [
            .. fragments
                .Select(fragment => fragment with { Text = Clean(fragment.Text) })
                .Where(fragment => fragment.Text.Length > 0),
        ];
}
