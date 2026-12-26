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

import { QueryClient } from '@tanstack/vue-query';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { chatKey, chatLineLimit, type ChatLine } from '@/api/chat';

import type { ChatMessagePayload } from '../payloads';
import { FakeHubConnection, fakeSignalR } from './fakeSignalR';

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

type Hub = typeof import('../dashboardHub');

// The hub sends such a line and the feed holds it, so it is both.
type SentLine = ChatMessagePayload & ChatLine;

const line = (id: string, channelId: string, userId: string = 'u1'): SentLine => ({
  id,
  channelId,
  kind: 'message',
  userId,
  displayName: userId,
  username: userId,
  message: `message ${id}`,
  fragments: [],
  userType: 'viewer',
  isSubscriber: false,
  isVip: false,
  isArtist: false,
  isModerator: false,
  isBroadcaster: false,
  isCheer: false,
  isCommand: false,
  badges: [],
  bitsAmount: 0,
  color: null,
  messageType: 'text',
  replyToMessageId: null,
  replyParentMessageBody: null,
  replyParentUserName: null,
  timestamp: '2026-10-13T10:00:00Z',
  provider: 'twitch',
});

async function started(): Promise<[Hub, QueryClient, FakeHubConnection]> {
  const hub = await import('../dashboardHub');
  const queries = new QueryClient();

  await hub.startDashboardHub(queries);

  return [hub, queries, FakeHubConnection.at(FakeHubConnection.instances.length - 1)];
}

const lines = (queries: QueryClient, channelId: string): ChatLine[] | undefined =>
  queries.getQueryData<ChatLine[]>(chatKey(channelId));

beforeEach(() => {
  vi.resetModules();
  FakeHubConnection.instances = [];
});

describe('ChatMessage', () => {
  it('lands in the cache of the channel named in the line, not the channel the hub watches', async () => {
    const [hub, queries, connection] = await started();

    await hub.watchChannel('A');
    queries.setQueryData<ChatLine[]>(chatKey('A'), []);
    queries.setQueryData<ChatLine[]>(chatKey('B'), []);

    connection.receive('ChatMessage', line('m1', 'B'));

    expect(lines(queries, 'B')?.map((l) => l.id)).toEqual(['m1']);
    expect(lines(queries, 'A')).toEqual([]);
  });

  it('ignores a line whose id is already in the feed', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [line('m1', 'A')]);

    connection.receive('ChatMessage', { ...line('m1', 'A'), message: 'sent again' });
    connection.receive('ChatMessage', line('m2', 'A'));

    expect(lines(queries, 'A')?.map((l) => [l.id, l.message])).toEqual([
      ['m1', 'message m1'],
      ['m2', 'message m2'],
    ]);
  });

  it('keeps the newest 500 lines and drops the oldest one when the 501st arrives', async () => {
    const [, queries, connection] = await started();
    const full: ChatLine[] = Array.from({ length: chatLineLimit }, (_, index) =>
      line(`m${index}`, 'A'),
    );

    queries.setQueryData<ChatLine[]>(chatKey('A'), full);

    connection.receive('ChatMessage', line('newest', 'A'));

    const feed = lines(queries, 'A');

    expect(feed).toHaveLength(chatLineLimit);
    expect(feed?.[0]?.id).toBe('m1');
    expect(feed?.at(-1)?.id).toBe('newest');
  });

  // Owner 2026-10-14: "where do these come from? they are not from now". Old lines sent again after a
  // restart landed under today's chat.
  it('puts a line by its time, so an old line sent again lands in its own place', async () => {
    const [, queries, connection] = await started();
    const at = (id: string, timestamp: string) => ({ ...line(id, 'A'), timestamp }) as const satisfies ChatMessagePayload;

    queries.setQueryData<ChatLine[]>(chatKey('A'), [
      at('morning', '2026-10-14T08:00:00Z'),
      at('evening', '2026-10-14T18:00:00Z'),
    ]);

    connection.receive('ChatMessage', at('noon', '2026-10-14T12:00:00+00:00'));
    connection.receive('ChatMessage', at('night', '2026-10-14T18:01:00Z'));

    expect(lines(queries, 'A')?.map((l) => l.id)).toEqual(['morning', 'noon', 'evening', 'night']);
  });
});

const channelEvent = (type: string, broadcasterId: string, data: unknown): unknown => ({
  type,
  broadcasterId,
  userId: null,
  userDisplayName: null,
  data,
  timestamp: '2026-10-13T10:00:00Z',
});

describe('chat moderation events', () => {
  it('chat_cleared keeps native feed events visible while marking message rows', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [
      line('m1', 'A'),
      {
        ...line('notice:1', 'A'),
        kind: 'notice',
        noticeType: 'announcement',
      },
      {
        ...line('moderation:1', 'A'),
        kind: 'moderation',
        noticeType: 'chat_clear',
      },
    ]);

    connection.receive('ChannelEvent', channelEvent('chat_cleared', 'A', {}));

    expect(lines(queries, 'A')?.map((item) => [item.id, item.removed])).toEqual([
      ['m1', 'cleared'],
      ['notice:1', undefined],
      ['moderation:1', undefined],
    ]);
  });

  it('message_deleted marks exactly the line with that id and leaves the others', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [
      line('m1', 'A'),
      line('m2', 'A'),
      line('m3', 'A'),
    ]);

    queries.setQueryData<ChatLine[]>(chatKey('B'), [line('m2', 'B')]);

    connection.receive(
      'ChannelEvent',
      channelEvent('message_deleted', 'A', {
        messageId: 'm2',
        deletedByUserId: 'mod',
        targetUserId: 'u1',
        deletedByDisplayName: 'Mod',
      }),
    );

    expect(lines(queries, 'A')?.map((l) => [l.id, l.removed])).toEqual([
      ['m1', undefined],
      ['m2', 'deleted'],
      ['m3', undefined],
    ]);

    expect(lines(queries, 'B')?.[0]?.removed).toBeUndefined();
  });

  it('chat_cleared marks every line of that channel and no line of another channel', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [line('m1', 'A'), line('m2', 'A', 'u2')]);
    queries.setQueryData<ChatLine[]>(chatKey('B'), [line('m3', 'B')]);

    connection.receive(
      'ChannelEvent',
      channelEvent('chat_cleared', 'A', { clearedByUserId: 'mod' }),
    );

    expect(lines(queries, 'A')?.map((l) => l.removed)).toEqual(['cleared', 'cleared']);
    expect(lines(queries, 'B')?.map((l) => l.removed)).toEqual([undefined]);
  });

  it('chat_cleared as end-of-stream cleanup leaves every line unmarked', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [line('m1', 'A'), line('m2', 'A', 'u2')]);

    connection.receive(
      'ChannelEvent',
      channelEvent('chat_cleared', 'A', { clearedByUserId: '', keepsMessages: true }),
    );

    expect(lines(queries, 'A')?.map((l) => l.removed)).toEqual([undefined, undefined]);
  });

  it('user_messages_cleared marks the lines of that person in that channel only', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [line('m1', 'A', 'u1'), line('m2', 'A', 'u2')]);
    queries.setQueryData<ChatLine[]>(chatKey('B'), [line('m3', 'B', 'u1')]);

    connection.receive(
      'ChannelEvent',
      channelEvent('user_messages_cleared', 'A', {
        targetUserId: 'u1',
        targetUserDisplayName: 'U1',
        targetUserLogin: 'u1',
      }),
    );

    expect(lines(queries, 'A')?.map((l) => [l.userId, l.removed])).toEqual([
      ['u1', 'purged'],
      ['u2', undefined],
    ]);

    expect(lines(queries, 'B')?.[0]?.removed).toBeUndefined();
  });

  // One number can belong to a person on Twitch and to someone else on Kick.
  it.each([
    ['kick', ['purged', undefined]],
    ['twitch', [undefined, 'purged']],
    [undefined, [undefined, 'purged']],
  ])(
    'a purge of the %s person leaves the person with the same number on the other platform alone',
    async (targetPlatform: string | undefined, removed: (string | undefined)[]) => {
      const [, queries, connection] = await started();

      queries.setQueryData<ChatLine[]>(chatKey('A'), [
        { ...line('m1', 'A', '55'), provider: 'kick' },
        line('m2', 'A', '55'),
      ]);

      connection.receive(
        'ChannelEvent',
        channelEvent('user_messages_cleared', 'A', {
          targetUserId: '55',
          targetUserDisplayName: 'Same number',
          targetUserLogin: 'same_number',
          targetPlatform,
        }),
      );

      expect(lines(queries, 'A')?.map((l) => l.removed)).toEqual(removed);
    },
  );

  it.each([
    ['kick', ['banned', undefined]],
    ['twitch', [undefined, 'banned']],
    [undefined, [undefined, 'banned']],
  ])(
    'a ban of the %s person leaves the person with the same number on the other platform alone',
    async (targetPlatform: string | undefined, removed: (string | undefined)[]) => {
      const [, queries, connection] = await started();

      queries.setQueryData<ChatLine[]>(chatKey('A'), [
        { ...line('m1', 'A', '55'), provider: 'kick' },
        line('m2', 'A', '55'),
      ]);

      connection.receive('ModAction', {
        action: 'ban',
        moderatorId: 'mod',
        targetUserId: '55',
        targetPlatform,
        reason: null,
        durationSeconds: null,
        broadcasterId: 'A',
      });

      expect(lines(queries, 'A')?.map((l) => l.removed)).toEqual(removed);
    },
  );

  it('purges a history message whose removal field is null', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [{ ...line('m1', 'A', 'u1'), removed: null }]);

    connection.receive(
      'ChannelEvent',
      channelEvent('user_messages_cleared', 'A', {
        targetUserId: 'u1',
        targetUserDisplayName: 'U1',
        targetUserLogin: 'u1',
      }),
    );

    expect(lines(queries, 'A')?.[0]?.removed).toBe('purged');
  });

  it.each([
    ['timeout', 600, 'timeout', 600],
    ['timeout', 1_209_600, 'timeout', 1_209_600],
    ['ban', null, 'banned', undefined],
  ])(
    'a %s mod action of %s seconds marks that person lines in that channel only, with its length',
    async (
      action: string,
      durationSeconds: number | null,
      removed: string,
      length: number | undefined,
    ) => {
      const [, queries, connection] = await started();

      queries.setQueryData<ChatLine[]>(chatKey('A'), [
        line('m1', 'A', 'u1'),
        line('m2', 'A', 'u2'),
      ]);

      queries.setQueryData<ChatLine[]>(chatKey('B'), [line('m3', 'B', 'u1')]);

      connection.receive('ModAction', {
        action,
        moderatorId: 'mod',
        targetUserId: 'u1',
        reason: null,
        durationSeconds,
        broadcasterId: 'A',
      });

      expect(lines(queries, 'A')?.map((l) => [l.userId, l.removed, l.timeoutSeconds])).toEqual([
        ['u1', removed, length],
        ['u2', undefined, undefined],
      ]);

      expect(lines(queries, 'B')?.[0]?.removed).toBeUndefined();
    },
  );

  it('the purge Twitch sends with a timeout keeps the timeout and its length', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [line('m1', 'A', 'u1')]);

    connection.receive('ModAction', {
      action: 'timeout',
      moderatorId: 'mod',
      targetUserId: 'u1',
      reason: null,
      durationSeconds: 300,
      broadcasterId: 'A',
    });

    connection.receive(
      'ChannelEvent',
      channelEvent('user_messages_cleared', 'A', {
        targetUserId: 'u1',
        targetUserDisplayName: 'U1',
        targetUserLogin: 'u1',
      }),
    );

    expect(lines(queries, 'A')?.map((l) => [l.removed, l.timeoutSeconds])).toEqual([
      ['timeout', 300],
    ]);
  });

  it('an unban mod action leaves the feed alone', async () => {
    const [, queries, connection] = await started();

    queries.setQueryData<ChatLine[]>(chatKey('A'), [line('m1', 'A', 'u1')]);

    connection.receive('ModAction', {
      action: 'unban',
      moderatorId: 'mod',
      targetUserId: 'u1',
      reason: null,
      durationSeconds: null,
      broadcasterId: 'A',
    });

    expect(lines(queries, 'A')?.[0]?.removed).toBeUndefined();
  });
});
