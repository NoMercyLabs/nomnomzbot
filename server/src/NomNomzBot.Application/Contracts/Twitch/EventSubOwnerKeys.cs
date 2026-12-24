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

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// Identifies which Twitch user's token owns a WebSocket EventSub session (twitch-eventsub §3.3). Twitch rejects
/// subscriptions created by different users on one WebSocket session ("websocket transport cannot have
/// subscriptions created by different users"), so the transport keeps ONE session per token owner: the bot's
/// session carries the chat-read topics of the channels that picked the shared bot (created with the bot token),
/// and each broadcaster gets their OWN session carrying their authorized topics, and their chat-read topics when
/// the shared bot is not picked (created with that broadcaster's token). The owner
/// key is the session bucket: <see cref="Bot"/> for the bot-owned set, or the broadcaster's tenant Guid string
/// for a broadcaster-owned set.
/// </summary>
public static class EventSubOwnerKeys
{
    /// <summary>The shared bot's session: the chats it was picked for and its own whispers.</summary>
    public const string Bot = "bot";

    /// <summary>
    /// The session bound to this instance's conduit shard (twitch-eventsub §10). It carries no subscription of
    /// its own — the conduit routes every conduit subscription's notifications to it — so no token owns it.
    /// </summary>
    public const string ConduitShard = "conduit-shard";

    /// <summary>
    /// The owner key for a subscription: the broadcaster's tenant Guid when it rides the broadcaster's token,
    /// otherwise <see cref="Bot"/>. Mirrors <c>IEventSubConditionBuilder.RequiresBroadcasterToken</c> so the
    /// session bucket and the token that creates the sub always agree.
    /// </summary>
    public static string For(Guid broadcasterId, bool requiresBroadcasterToken) =>
        requiresBroadcasterToken ? broadcasterId.ToString() : Bot;

    /// <summary>
    /// The session a signed-in viewer reads an off-bot channel's chat on, with the viewer's own token. Its
    /// frames go to the viewer's own sink, never to the bot pipeline.
    /// </summary>
    public static string Viewer(Guid userId) => $"viewer:{userId}";

    /// <summary>
    /// The session that reads the chat of the channels a moderator moderates, on the moderator's own token.
    /// Its frames are forwarded to the bot pipeline, which stays silent for channels that did not onboard.
    /// </summary>
    public static string Moderator(Guid userId) => $"moderator:{userId}";
}
