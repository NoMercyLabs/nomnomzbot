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

import {
  chatEmotesOptions,
  chatKey,
  chatLineLimit,
  viewerChatKey,
  type ChatEmoteEntry,
  type ChatLine,
  type ChatLineMark,
} from '@/api/chat';
import type { KeyParts } from '@/lib/array';

import { channelEventLine, isRepeatStep } from './channelEventLines';
import { hasChatTwin, withoutEventTwin } from './eventTwins';
import type { HubEventContext, HubEventHandler } from './hubEvent';
import type {
  ChannelEventPayload,
  ChatClearedPayload,
  ChatMessagePayload,
  MessageDeletedPayload,
  ModActionPayload,
  RedemptionActivityPayload,
  RewardRedeemedPayload,
  UserMessagesClearedPayload,
} from './payloads';
import { adoptChatFragments, redemptionFragments } from './redemptionEmotes';
import { activityLine, rewardLine } from './redemptionLines';

// A removed line stays in the feed, marked, so the page decides whether to hide or strike it.
function markLines(
  queries: HubEventContext['queries'],
  channelId: string,
  mark: ChatLineMark,
  applies: (line: ChatLine) => boolean,
): void {
  for (const key of feedKeys(channelId)) {
    queries.setQueryData<ChatLine[]>(key, (feed) =>
      feed?.map((line) =>
        applies(line)
          ? { ...line, ...mark }
          : line));
  }
}

// One channel has two feeds: the operator chat and the viewer chat. A push updates whichever is loaded.
function feedKeys(channelId: string): KeyParts[] {
  return [chatKey(channelId), viewerChatKey(channelId)];
}

// A line goes in by its time, not by when it arrived: an old line sent again after a restart lands in its
// own place, not under today's chat (owner 2026-10-14: "where do these come from? they are not from now").
export function inOrder(feed: readonly ChatLine[], line: ChatLine): ChatLine[] {
  const at = Date.parse(line.timestamp);
  const later = feed.findIndex((existing) =>
    Date.parse(existing.timestamp) > at);
  const index = later === -1
    ? feed.length
    : later;

  return [...feed.slice(0, index), line, ...feed.slice(index)];
}

// A timeout and a ban say what happened; Twitch also sends a purge for them, which must not wipe that.
function modActionMark(action: ModActionPayload) {
  if (action.action === 'timeout') {
    return { removed: 'timeout', timeoutSeconds: action.durationSeconds ?? undefined } as const satisfies ChatLineMark;
  }

  if (action.action === 'ban') {
    return { removed: 'banned' } as const satisfies ChatLineMark;
  }

  return null;
}

// A redemption's input shows the emotes of its chat line; a chat line that comes second fills them in.
function withEmotes(
  queries: HubEventContext['queries'],
  feed: readonly ChatLine[],
  line: ChatLine,
): ChatLine[] {
  const { queryKey } = chatEmotesOptions(line.channelId);
  const catalog = queries.getQueryData<ChatEmoteEntry[]>(queryKey) ?? [];
  const shown = line.messageType === 'redemption'
    ? { ...line, fragments: redemptionFragments(line, feed, catalog) }
    : line;

  return inOrder(adoptChatFragments(feed, shown), shown);
}

// The server's copy of a line this browser sent takes the pending line's place and row key; a copy that
// arrived first, before the send call answered, is dropped so the feed keeps one line. Null: no such line.
export function confirmSent(feed: readonly ChatLine[], line: ChatLine): ChatLine[] | null {
  const pending = feed.find((existing) =>
    existing.sending?.messageId === line.id);

  if (!pending)
    return null;

  const confirmed: ChatLine = { ...line, localKey: pending.localKey };

  return feed
    .filter((existing) =>
      existing === pending || existing.id !== line.id)
    .map((existing) =>
      existing === pending
        ? confirmed
        : existing);
}

function joinFeed(queries: HubEventContext['queries'], feed: ChatLine[], line: ChatLine): ChatLine[] {
  const confirmed = confirmSent(feed, line);

  if (confirmed)
    return confirmed;

  if (feed.some((existing) => existing.id === line.id))
    return feed;

  return withEmotes(queries, withoutEventTwin(feed, line), line).slice(-chatLineLimit);
}

// A channel event joins the feed unless its chat line already tells it, or it repeats a hype train level.
function appendEventLine(queries: HubEventContext['queries'], line: ChatLine): void {
  for (const key of feedKeys(line.channelId)) {
    queries.setQueryData<ChatLine[]>(key, (feed) =>
      feed && !hasChatTwin(feed, line) && !isRepeatStep(feed, line)
        ? joinFeed(queries, feed, line)
        : feed);
  }
}

// A new line joins its channel's feed once, by its place in time; a feed never loaded has no cache to join.
function appendLine(queries: HubEventContext['queries'], line: ChatLine): void {
  for (const key of feedKeys(line.channelId)) {
    queries.setQueryData<ChatLine[]>(key, (feed) =>
      feed
        ? joinFeed(queries, feed, line)
        : feed);
  }
}

// One connection watches many channels, so every handler files by the channel the payload names, not the joined one.
// A channel whose feed was never loaded has no cache; the page seeds it from the history call.
export const chatHandlers: [
  HubEventHandler<ChatMessagePayload>,
  HubEventHandler<RewardRedeemedPayload>,
  HubEventHandler<RedemptionActivityPayload>,
  HubEventHandler<ChannelEventPayload>,
  HubEventHandler<ModActionPayload>,
] = [
  {
    event: 'ChatMessage',
    handle: ({ queries }, message) => {
      appendLine(queries, message);
    },
  },
  {
    event: 'RewardRedeemed',
    handle: ({ queries }, reward) => {
      appendLine(queries, rewardLine(reward));
    },
  },
  {
    event: 'RedemptionActivity',
    handle: ({ queries }, activity) => {
      appendLine(queries, activityLine(activity));
    },
  },
  {
    event: 'ChannelEvent',
    handle: ({ queries }, event) => {
      const eventLine = channelEventLine(event);

      if (eventLine) {
        appendEventLine(queries, eventLine);
      }

      if (event.type === 'message_deleted') {
        const { messageId } = event.data as MessageDeletedPayload;

        markLines(
          queries,
          event.broadcasterId,
          { removed: 'deleted' },
          (line) => line.id === messageId,
        );
      }

      if (event.type === 'chat_cleared' && !(event.data as ChatClearedPayload).keepsMessages) {
        markLines(queries, event.broadcasterId, { removed: 'cleared' },
          (line) => !line.kind || line.kind === 'message');
      }

      if (event.type === 'user_messages_cleared') {
        const { targetUserId } = event.data as UserMessagesClearedPayload;
        const isUnmarkedLineOf = (line: ChatLine): boolean =>
          (!line.kind || line.kind === 'message') && line.userId === targetUserId && line.removed == null;

        markLines(queries, event.broadcasterId, { removed: 'purged' }, isUnmarkedLineOf);
      }
    },
  },
  {
    event: 'ModAction',
    handle: ({ queries }, action) => {
      const mark = modActionMark(action);

      if (!mark) return;

      markLines(queries, action.broadcasterId, mark, (line) =>
        line.userId === action.targetUserId);
    },
  },
];
