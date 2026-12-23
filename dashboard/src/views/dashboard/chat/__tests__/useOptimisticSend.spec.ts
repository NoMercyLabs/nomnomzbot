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

// Stoney 2026-12-22: "when i type a message in chat, i want direct feedback and not have to wait for the event
// to be fired from the server, this should be optimistic ui". The send call and the hub are faked; the feed
// cache, the hub handler and the composable are the real ones.
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { createApp } from 'vue';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { currentUserQuery, type CurrentUser } from '@/api/auth';
import { chatHistoryOptions, chatKey, type ChatLine } from '@/api/chat';
import { confirmWaitMs } from '@/api/chatSent';
import type { components } from '@/api/schema';
import { i18n } from '@/i18n';
import type { ChatMessagePayload } from '@/realtime/payloads';
import { FakeHubConnection, fakeSignalR } from '@/realtime/__tests__/fakeSignalR';

import { useOptimisticSend } from '../useOptimisticSend';

vi.mock('@microsoft/signalr', (importOriginal) =>
  fakeSignalR(importOriginal));

type Answer = {
  data?: { data: { messageId: string } };
  error?: { message: string; code?: string };
  response: { ok: boolean; status: number };
};

type HistoryAnswer = {
  data: { data: ChatMessagePayload[] };
  response: { ok: boolean; status: number };
};

type ChatPaint = components['schemas']['ChatPaint'];

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<HistoryAnswer>>(),
  POST: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  use: vi.fn<(middleware: unknown) => void>(),
}));

vi.mock('@/api/client', () => ({ client: http }));

const channel = 'c1';
const ok = { ok: true, status: 200 } as const;

const me = {
  id: 'internal-me',
  username: 'stoney_eagle',
  displayName: 'Stoney_Eagle',
  color: '#00ff00',
  broadcasterType: 'affiliate',
  isAdmin: false,
  createdAt: '2020-01-01T00:00:00Z',
  platformPermissions: [],
} as const satisfies CurrentUser;

// The hub sends such a line and the feed holds it, so it is both.
type SentLine = ChatMessagePayload & ChatLine;

const chatLine = (id: string, message: string, username: string = 'viewer'): SentLine => ({
  id,
  channelId: channel,
  kind: 'message',
  userId: `${username}-id`,
  displayName: username,
  username,
  message,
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
  timestamp: '2026-12-22T10:00:00Z',
  provider: 'twitch',
});

const sentAnswer = (messageId: string) =>
  ({ data: { data: { messageId } }, response: ok }) as const satisfies Answer;

type Outbox = ReturnType<typeof useOptimisticSend>;

async function started(): Promise<{
  queries: QueryClient;
  outbox: Outbox;
  hub: FakeHubConnection;
}> {
  const dashboardHub = await import('@/realtime/dashboardHub');
  const queries = new QueryClient();
  let outbox!: Outbox;

  queries.setQueryData(currentUserQuery.queryKey, me);
  queries.setQueryData<ChatLine[]>(chatKey(channel), [chatLine('old-1', 'hello')]);
  await dashboardHub.startDashboardHub(queries);

  const app = createApp({
    setup() {
      outbox = useOptimisticSend(() =>
        channel, 'operator');

      return () => null;
    },
  });

  app.use(i18n);
  app.use(VueQueryPlugin, { queryClient: queries });
  app.mount(document.createElement('div'));

  return {
    queries,
    outbox,
    hub: FakeHubConnection.at(FakeHubConnection.instances.length - 1),
  };
}

const feed = (queries: QueryClient): ChatLine[] =>
  queries.getQueryData<ChatLine[]>(chatKey(channel)) ?? [];

const settle = (): Promise<void> => new Promise((done) => setTimeout(done, 0));

function heldSend(): (answer: Answer) => void {
  let finish: (answer: Answer) => void = () => {};

  http.POST.mockReturnValueOnce(new Promise<Answer>((done) => (finish = done)));

  return (answer) =>
    finish(answer);
}

beforeEach(() => {
  vi.resetModules();
  FakeHubConnection.instances = [];
  http.GET.mockReset();
  http.POST.mockReset();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('useOptimisticSend', () => {
  it('puts the line in the feed with your name before the send call answers', async () => {
    heldSend();
    const { queries, outbox } = await started();

    outbox.send('hi chat', null);

    const last = feed(queries).at(-1);

    expect(last?.message).toBe('hi chat');
    expect(last?.displayName).toBe('Stoney_Eagle');
    expect(last?.color).toBe('#00ff00');
    expect(last?.sending?.state).toBe('pending');
  });

  it('swaps the hub copy in at the same place when it arrives after the send call', async () => {
    const finish = heldSend();
    const { queries, outbox, hub } = await started();

    outbox.send('hi chat', null);
    const pending = feed(queries).at(-1);

    finish(sentAnswer('tw-1'));
    await settle();
    hub.receive('ChatMessage', chatLine('tw-1', 'hi chat', 'stoney_eagle'));

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-1']);
    expect(feed(queries)[1]?.localKey).toBe(pending?.localKey);
    expect(feed(queries)[1]?.sending).toBeUndefined();
  });

  it('keeps one line when the hub copy arrives before the send call answers', async () => {
    const finish = heldSend();
    const { queries, outbox, hub } = await started();

    outbox.send('hi chat', null);
    hub.receive('ChatMessage', chatLine('tw-1', 'hi chat', 'stoney_eagle'));
    finish(sentAnswer('tw-1'));
    await settle();

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-1']);
    expect(feed(queries)[1]?.sending).toBeUndefined();
  });

  it('keeps a refused line with the reason, sends it once more on Retry, and confirms it', async () => {
    http.POST.mockResolvedValueOnce({ error: { message: 'You are sending too fast.' }, response: { ok: false, status: 429 } });
    const { queries, outbox, hub } = await started();

    outbox.send('too fast', null);
    await settle();

    const refused = feed(queries).at(-1) as ChatLine;

    expect(refused.sending?.state).toBe('failed');
    expect(refused.sending?.reason).toContain('You are sending too fast.');

    http.POST.mockResolvedValueOnce(sentAnswer('tw-2'));
    outbox.retry(refused);
    await settle();
    hub.receive('ChatMessage', chatLine('tw-2', 'too fast', 'stoney_eagle'));

    expect(http.POST).toHaveBeenCalledTimes(2);
    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-2']);
  });

  it('removes a refused line on dismiss', async () => {
    http.POST.mockResolvedValueOnce({ error: { message: 'Nope.' }, response: { ok: false, status: 400 } });
    const { queries, outbox } = await started();

    outbox.send('gone', null);
    await settle();
    outbox.dismiss(feed(queries).at(-1) as ChatLine);

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1']);
  });

  it('says AutoMod holds the message instead of not sent', async () => {
    http.POST.mockResolvedValueOnce({
      error: { message: 'AutoMod is holding the message for review.', code: 'automod_held' },
      response: { ok: false, status: 409 },
    });

    const { queries, outbox } = await started();

    outbox.send('held words', null);
    await settle();

    expect(feed(queries).at(-1)?.sending?.state).toBe('held');
  });

  it('keeps the order of two messages sent fast, whichever answer comes first', async () => {
    const finishFirst = heldSend();
    const finishSecond = heldSend();
    const { queries, outbox, hub } = await started();

    outbox.send('first', null);
    outbox.send('second', null);
    finishSecond(sentAnswer('tw-b'));
    finishFirst(sentAnswer('tw-a'));
    await settle();
    hub.receive('ChatMessage', chatLine('tw-b', 'second', 'stoney_eagle'));
    hub.receive('ChatMessage', chatLine('tw-a', 'first', 'stoney_eagle'));

    expect(feed(queries).map((line) => line.message)).toEqual(['hello', 'first', 'second']);
    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-a', 'tw-b']);
  });

  it('matches by sender and text after 10 seconds when the send call gave no id', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout'] });
    http.POST.mockResolvedValueOnce({ response: ok });
    const { queries, outbox, hub } = await started();

    outbox.send('no id', null);
    await vi.advanceTimersByTimeAsync(0);
    hub.receive('ChatMessage', { ...chatLine('tw-3', 'no id', 'stoney_eagle'), timestamp: new Date().toISOString() });
    await vi.advanceTimersByTimeAsync(confirmWaitMs);

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-3']);
  });

  it('swaps in a server copy that comes 90 seconds after the send, by the receipt id', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout'] });
    http.POST.mockResolvedValueOnce(sentAnswer('tw-late'));
    const { queries, outbox, hub } = await started();

    outbox.send('!raid temptic404', null);
    await vi.advanceTimersByTimeAsync(confirmWaitMs);
    const early = feed(queries).at(-1);

    await vi.advanceTimersByTimeAsync(80_000);
    hub.receive('ChatMessage', chatLine('tw-late', '!raid temptic404', 'stoney_eagle'));

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-late']);
    expect(feed(queries)[1]?.localKey).toBe(early?.localKey);
    expect(feed(queries)[1]?.unconfirmed).toBeUndefined();
  });

  it('swaps in a late server copy by sender and text when the receipt had no id', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout'] });
    http.POST.mockResolvedValueOnce({ response: ok });
    const { queries, outbox, hub } = await started();

    outbox.send('no id', null);
    await vi.advanceTimersByTimeAsync(confirmWaitMs + 80_000);

    hub.receive('ChatMessage', {
      ...chatLine('tw-4', 'no id', 'stoney_eagle'),
      timestamp: new Date().toISOString(),
    });

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-4']);
  });

  it('keeps a later line with the same words once the early line has its copy', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout'] });
    http.POST.mockResolvedValueOnce(sentAnswer('tw-late'));
    const { queries, outbox, hub } = await started();

    outbox.send('again', null);
    await vi.advanceTimersByTimeAsync(confirmWaitMs);
    hub.receive('ChatMessage', chatLine('tw-late', 'again', 'stoney_eagle'));
    hub.receive('ChatMessage', chatLine('tw-next', 'again', 'stoney_eagle'));

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-late', 'tw-next']);
  });

  it('brings no second copy when the history loads again beside an early line', async () => {
    vi.useFakeTimers({ toFake: ['setTimeout'] });
    http.POST.mockResolvedValueOnce(sentAnswer('tw-late'));
    const { queries, outbox } = await started();

    outbox.send('!raid temptic404', null);
    await vi.advanceTimersByTimeAsync(confirmWaitMs);

    http.GET.mockResolvedValueOnce({
      data: {
        data: [
          chatLine('old-1', 'hello'),
          chatLine('tw-late', '!raid temptic404', 'stoney_eagle'),
        ],
      },
      response: ok,
    });

    await queries.query({ ...chatHistoryOptions(queries, channel), staleTime: 0 });

    expect(feed(queries).map((line) => line.id)).toEqual(['old-1', 'tw-late']);
  });

  it('gives the early line the avatar, pronouns and paint of your own latest line', async () => {
    http.POST.mockResolvedValueOnce(sentAnswer('tw-5'));
    const { queries, outbox } = await started();
    const paint = {
      id: 'p1',
      name: 'Gold',
      isImageOnly: false,
    } as const satisfies ChatPaint;

    queries.setQueryData<ChatLine[]>(chatKey(channel), [
      {
        ...chatLine('own-1', 'earlier', 'stoney_eagle'),
        avatarUrl: 'https://cdn.example/stoney.png',
        pronouns: 'he/him',
        paint,
      },
    ]);

    outbox.send('hi again', null);

    const early = feed(queries).at(-1);

    expect(early?.avatarUrl).toBe('https://cdn.example/stoney.png');
    expect(early?.pronouns).toBe('he/him');
    expect(early?.paint).toEqual(paint);
  });
});
