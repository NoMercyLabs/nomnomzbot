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

// A sent message shows in the feed at once (Stoney 2026-12-22: "i want direct feedback and not have to wait
// for the event to be fired from the server"). The server's copy takes its place by the platform's message id;
// a refused send keeps the text in the feed with the reason, a Retry and a dismiss.
import { useQueryClient } from '@tanstack/vue-query';
import { onScopeDispose } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCurrentUser, type CurrentUser } from '@/api/auth';
import {
  chatEmotesOptions,
  chatKey,
  sendChatMessage,
  sendViewerChatMessage,
  viewerChatEmotesKey,
  viewerChatKey,
  type ChatEmoteEntry,
  type ChatLine,
  type ChatLineSending,
  type SendFeed,
} from '@/api/chat';
import { chatIdentityKey, type ChatIdentity } from '@/api/chatIdentity';
import { ApiError } from '@/api/errors';
import { askWhenPermissionMissing } from '@/composables/ownPermission';
import type { KeyParts } from '@/lib/array';
import { errorText } from '@/lib/errors';
import { confirmSent, confirmWaitMs, twinOf } from '@/api/chatSent';
import { emotesFromCatalog } from '@/realtime/redemptionEmotes';

type Sending = ChatLineSending['sending'];

type Sender = {
  own: ChatLine | undefined;
  identity: ChatIdentity | null | undefined;
  user: CurrentUser;
};

const automodHeld = 'automod_held';

const feedKey = (feed: SendFeed, channelId: string): KeyParts =>
  feed === 'viewer'
    ? viewerChatKey(channelId)
    : chatKey(channelId);

const emotesKey = (feed: SendFeed, channelId: string): KeyParts =>
  feed === 'viewer'
    ? viewerChatEmotesKey(channelId)
    : chatEmotesOptions(channelId).queryKey;

function isOwnLine(line: ChatLine, username: string): boolean {
  return !line.sending && line.username.toLowerCase() === username.toLowerCase();
}

// The line shows as sent and keeps its receipt id, so a server copy that comes later still takes its place.
function unconfirmed(line: ChatLine): ChatLine {
  const { sending, ...sent } = line;

  return { ...sent, unconfirmed: { messageId: sending?.messageId ?? null } };
}

// Name, color, badges, picture, pronouns and paint come from your own latest line here; name, color and
// badges else from your chat identity, else your account.
function pendingLine(
  channelId: string,
  message: string,
  reply: ChatLine | null,
  sender: Sender,
  fragments: ChatLine['fragments'],
): ChatLine {
  const { own, identity, user } = sender;
  const key = `pending-${crypto.randomUUID()}`;

  return {
    id: key,
    localKey: key,
    channelId,
    userId: own?.userId ?? '',
    displayName: own?.displayName ?? identity?.displayName ?? user.displayName,
    username: own?.username ?? user.username,
    message,
    fragments,
    userType: own?.userType ?? '',
    isSubscriber: own?.isSubscriber ?? false,
    isVip: own?.isVip ?? false,
    isModerator: own?.isModerator ?? false,
    isBroadcaster: own?.isBroadcaster ?? false,
    isCheer: false,
    isCommand: false,
    badges: own?.badges ?? identity?.badges ?? [],
    bitsAmount: 0,
    color: own?.color ?? identity?.color ?? user.color ?? null,
    messageType: 'text',
    replyToMessageId: reply?.id ?? null,
    replyParentMessageBody: reply?.message ?? null,
    replyParentUserName: reply?.displayName ?? null,
    timestamp: new Date().toISOString(),
    provider: 'twitch',
    isArtist: own?.isArtist ?? false,
    avatarUrl: own?.avatarUrl ?? null,
    pronouns: own?.pronouns ?? null,
    paint: own?.paint ?? null,
    kind: 'message',
  };
}

function replaceLine(lines: readonly ChatLine[], old: ChatLine, next: ChatLine): ChatLine[] {
  return lines.map((entry) =>
    entry === old
      ? next
      : entry);
}

// A sent line the hub never confirmed: the sender's own copy with the same text takes its place, else the
// server's accepted answer stands and the line shows as sent.
function settleUnconfirmed(lines: ChatLine[], localKey: string): ChatLine[] {
  const pending = lines.find((entry) =>
    entry.localKey === localKey && entry.sending?.state === 'pending');

  if (!pending?.sending)
    return lines;

  const twin = twinOf(lines, pending);

  if (!twin)
    return replaceLine(lines, pending, unconfirmed(pending));

  const matched: ChatLine = { ...pending, sending: { ...pending.sending, messageId: twin.id } };
  const marked = replaceLine(lines, pending, matched);

  return confirmSent(marked, twin) ?? marked;
}

export function useOptimisticSend(channelId: () => string | null, feed: SendFeed) {
  const queries = useQueryClient();
  const currentUser = useCurrentUser();
  const { t } = useI18n();
  const timers = new Map<ReturnType<typeof setTimeout>, ChatLine>();

  function linesOf(channel: string): ChatLine[] {
    return queries.getQueryData<ChatLine[]>(feedKey(feed, channel)) ?? [];
  }

  function edit(channel: string, change: (lines: ChatLine[]) => ChatLine[]): void {
    queries.setQueryData<ChatLine[]>(feedKey(feed, channel), (lines) =>
      lines
        ? change(lines)
        : lines);
  }

  function update(line: ChatLine, change: Partial<Sending>): void {
    edit(line.channelId, (lines) =>
      lines.map((entry) =>
        entry.localKey === line.localKey && entry.sending
          ? { ...entry, sending: { ...entry.sending, ...change } }
          : entry));
  }

  function settle(line: ChatLine): void {
    edit(line.channelId, (lines) =>
      settleUnconfirmed(lines, line.localKey ?? ''));
  }

  function watchConfirm(line: ChatLine): void {
    const timer = setTimeout(() => {
      timers.delete(timer);
      settle(line);
    }, confirmWaitMs);

    timers.set(timer, line);
  }

  // The hub's copy may already be in the feed when the send call answers; it then takes the pending place.
  function accepted(line: ChatLine, messageId: string | null): void {
    update(line, { messageId });

    const arrived = linesOf(line.channelId).find((entry) =>
      messageId !== null && entry.id === messageId && !entry.sending);

    if (!arrived) {
      watchConfirm(line);

      return;
    }

    edit(line.channelId, (lines) =>
      confirmSent(lines, arrived) ?? lines);
  }

  async function deliver(line: ChatLine): Promise<void> {
    const input = { message: line.message, replyToMessageId: line.replyToMessageId ?? null };

    try {
      const messageId = feed === 'viewer'
        ? await sendViewerChatMessage(line.channelId, input)
        : await sendChatMessage(line.channelId, input);

      accepted(line, messageId);
    } catch (error: unknown) {
      askWhenPermissionMissing(error);

      const held = error instanceof ApiError && error.serverCode === automodHeld;

      update(line, {
        state: held
          ? 'held'
          : 'failed',
        reason: errorText(error, t),
      });
    }
  }

  // False when there is no channel or no signed-in account yet: nothing was sent, so the box keeps the text.
  function send(message: string, reply: ChatLine | null): boolean {
    const channel = channelId();
    const user = currentUser.data.value;

    if (!channel || !user)
      return false;

    const catalog = queries.getQueryData<ChatEmoteEntry[]>(emotesKey(feed, channel)) ?? [];
    const sender = {
      own: [...linesOf(channel)].reverse().find((line) =>
        isOwnLine(line, user.username)),
      identity: queries.getQueryData<ChatIdentity | null>(chatIdentityKey(channel)),
      user,
    } as const satisfies Sender;
    const sending = {
      state: 'pending',
      feed,
      messageId: null,
      reason: null,
    } as const satisfies Sending;
    const fragments = emotesFromCatalog(message, catalog);
    const line: ChatLine = { ...pendingLine(channel, message, reply, sender, fragments), sending };

    edit(channel, (lines) => [...lines, line]);

    void deliver(line);

    return true;
  }

  function retry(line: ChatLine): void {
    update(line, { state: 'pending', reason: null });
    void deliver(line);
  }

  function dismiss(line: ChatLine): void {
    edit(line.channelId, (lines) =>
      lines.filter((entry) =>
        entry.localKey !== line.localKey || !entry.sending));
  }

  // The messages that did not go out and still wait in the feed for Retry.
  function unsent(): string[] {
    const channel = channelId();

    if (!channel)
      return [];

    return linesOf(channel)
      .filter((line) => line.sending?.state === 'failed')
      .map((line) => line.message);
  }

  // A send box that closes ends the wait at once, so no accepted line stays muted with nobody to settle it.
  onScopeDispose(() => {
    for (const [timer, line] of timers) {
      clearTimeout(timer);
      settle(line);
    }
  });

  return {
    send,
    retry,
    dismiss,
    unsent,
  };
}
