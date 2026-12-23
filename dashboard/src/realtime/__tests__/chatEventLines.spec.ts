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

// Stoney 2026-12-22: "i want all events to stand out from a normal chat message so if i don't want to hear
// rewards myself i still see them visually with importance". A channel event the hub pushes joins the feed.
import { QueryClient } from '@tanstack/vue-query';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { chatKey, type ChatLine } from '@/api/chat';
import type { JsonValue } from '@/lib/json';
import { eventBaseLine } from '@/realtime/redemptionLines';

import type { ChannelEventPayload } from '../payloads';
import { FakeHubConnection, fakeSignalR } from './fakeSignalR';

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

async function started(feed: ChatLine[]): Promise<[QueryClient, FakeHubConnection]> {
  const hub = await import('../dashboardHub');
  const queries = new QueryClient();

  await hub.startDashboardHub(queries);
  await hub.watchChannel('A');
  queries.setQueryData<ChatLine[]>(chatKey('A'), feed);

  return [queries, FakeHubConnection.at(FakeHubConnection.instances.length - 1)];
}

const ids = (queries: QueryClient): string[] =>
  (queries.getQueryData<ChatLine[]>(chatKey('A')) ?? []).map((line) =>
    line.id);

const lineAt = (queries: QueryClient, id: string): ChatLine | undefined =>
  queries.getQueryData<ChatLine[]>(chatKey('A'))?.find((line) =>
    line.id === id);

function channelEvent(type: string, data: JsonValue, timestamp: string): ChannelEventPayload {
  return {
    type,
    broadcasterId: 'A',
    userId: 'u9',
    userDisplayName: 'Raider',
    data,
    timestamp,
  };
}

function chatAt(id: string, timestamp: string, extra: Partial<ChatLine> = {}): ChatLine {
  const who = {
    userId: 'u9',
    displayName: 'Raider',
    username: 'raider',
    channelId: 'A',
    timestamp,
    message: 'hi',
    color: null,
  };

  return {
    ...eventBaseLine(id, who),
    kind: 'message',
    ...extra,
  };
}

beforeEach(() => {
  vi.resetModules();
  FakeHubConnection.instances = [];
});

describe('channel events in the chat feed', () => {
  it('a follow lands between the chat lines by its time, with who and the event type', async () => {
    const [queries, connection] = await started([
      chatAt('m1', '2026-12-22T20:00:00Z'),
      chatAt('m2', '2026-12-22T20:02:00Z'),
    ]);

    connection.receive('ChannelEvent', channelEvent(
      'follow',
      { displayName: 'NewFan', userId: 'u9' },
      '2026-12-22T20:01:00Z',
    ));

    expect(ids(queries)).toEqual(['m1', 'event:follow:2026-12-22T20:01:00Z:u9', 'm2']);
  });

  it('a Kick-style sub carries its tier and months on the line', async () => {
    const [queries, connection] = await started([]);

    connection.receive('ChannelEvent', channelEvent(
      'resub',
      {
        displayName: 'Loyal',
        tier: '2000',
        months: 14,
        message: 'still here',
      },
      '2026-12-22T20:01:00Z',
    ));

    expect(lineAt(queries, 'event:resub:2026-12-22T20:01:00Z:u9')).toMatchObject({
      displayName: 'Loyal',
      message: 'still here',
      event: {
        type: 'resub',
        tier: '2',
        months: 14,
      },
    });
  });

  it('a Twitch raid already told by its chat notice adds no second line', async () => {
    const notice = chatAt('notice:r1', '2026-12-22T20:01:00Z', {
      kind: 'notice',
      noticeType: 'raid',
      raidViewerCount: 40,
    });
    const [queries, connection] = await started([notice]);

    connection.receive('ChannelEvent', channelEvent(
      'raid',
      { fromDisplayName: 'Raider', viewerCount: 40 },
      '2026-12-22T20:01:02Z',
    ));

    expect(ids(queries)).toEqual(['notice:r1']);
  });

  it('the chat notice that arrives after its raid event takes the event line\'s place', async () => {
    const [queries, connection] = await started([]);

    connection.receive('ChannelEvent', channelEvent(
      'raid',
      { fromDisplayName: 'Raider', viewerCount: 40 },
      '2026-12-22T20:01:00Z',
    ));

    connection.receive('ChatMessage', chatAt('notice:r1', '2026-12-22T20:01:01Z', {
      kind: 'notice',
      noticeType: 'raid',
      raidViewerCount: 40,
    }));

    expect(ids(queries)).toEqual(['notice:r1']);
  });

  it('a hype train shows a new level once, not every contribution', async () => {
    const [queries, connection] = await started([]);

    connection.receive('ChannelEvent', channelEvent('hype_train_begin', { level: 1 }, '2026-12-22T20:00:00Z'));
    connection.receive('ChannelEvent', channelEvent('hype_train_progress', { level: 1 }, '2026-12-22T20:00:10Z'));
    connection.receive('ChannelEvent', channelEvent('hype_train_progress', { level: 2 }, '2026-12-22T20:00:20Z'));
    connection.receive('ChannelEvent', channelEvent('hype_train_progress', { level: 2 }, '2026-12-22T20:00:30Z'));

    expect(ids(queries)).toEqual([
      'event:hype_train_begin:2026-12-22T20:00:00Z:u9',
      'event:hype_train_progress:2026-12-22T20:00:20Z:u9',
    ]);
  });

  it('an event the server stored takes the stored id and its own platform', async () => {
    const [queries, connection] = await started([]);

    connection.receive('ChannelEvent', {
      ...channelEvent('stream_online', { title: 'Late night coding' }, '2026-12-22T20:00:00Z'),
      eventId: 'row-1',
      provider: 'kick',
    });

    expect(lineAt(queries, 'event:row-1')).toMatchObject({
      provider: 'kick',
      event: { type: 'stream_online', title: 'Late night coding' },
    });
  });

  it('an event the history already gave adds no second line', async () => {
    const stored = chatAt('event:row-1', '2026-12-22T20:00:00Z', { kind: 'event' });
    const [queries, connection] = await started([stored]);

    connection.receive('ChannelEvent', {
      ...channelEvent('follow', { displayName: 'NewFan' }, '2026-12-22T20:00:00Z'),
      eventId: 'row-1',
    });

    expect(ids(queries)).toEqual(['event:row-1']);
  });

  it('an anonymous gift already told by its chat notice adds no second line', async () => {
    const notice = chatAt('notice:g1', '2026-12-22T20:01:00Z', {
      kind: 'notice',
      noticeType: 'community_sub_gift',
      userId: '274598607',
      username: 'ananonymousgifter',
    });
    const [queries, connection] = await started([notice]);

    connection.receive('ChannelEvent', {
      ...channelEvent('gift', { count: 5 }, '2026-12-22T20:01:01Z'),
      userId: null,
      userDisplayName: null,
    });

    expect(ids(queries)).toEqual(['notice:g1']);
  });

  it('a moderation event draws no event line', async () => {
    const [queries, connection] = await started([]);

    connection.receive('ChannelEvent', channelEvent('lockdown_engaged', {}, '2026-12-22T20:00:00Z'));

    expect(ids(queries)).toEqual([]);
  });
});
