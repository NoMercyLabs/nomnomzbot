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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { createPinia, setActivePinia, type Pinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { DEFAULT_UNDO_MS } from '@/composables/useInlineFlow';
import { i18n } from '@/i18n';
import { useSaveErrorsStore } from '@/stores/saveErrors';

import en from '../i18n/en.json';
import HomeView from '../HomeView.vue';

type Options = { params?: { path?: Record<string, unknown> }; body?: unknown };
type Call = {
  method: string;
  path: string;
  body: unknown;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];
let answers: Record<string, () => Answer | Promise<Answer>> = {};
let resolveFails = false;

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });
const refused = (): Answer => ({
  error: { status: 'error' },
  response: { status: 403, ok: false },
});

const liveStats = {
  isLive: true,
  streamTitle: 'Building the bot',
  gameName: 'Software and Game Development',
  viewerCount: 20,
  followerCount: 346,
  subscriberCount: 12,
  platformsLive: ['twitch'],
  uptime: 3725,
};

let queue: Record<string, unknown>[] = [];

const heldMessage = (id: string, name: string, message: string) => ({
  id,
  source: 'automod',
  status: 'pending',
  targetTwitchUserId: `t-${id}`,
  targetUsernameSnapshot: name,
  messageContentSnapshot: message,
  autoModCategory: 'swearing',
  createdAt: '2026-10-13T10:00:00Z',
  resolvedAt: null,
  resolvedByName: null,
  resolutionAction: null,
}) as const satisfies Record<string, unknown>;

function freshAnswers() {
  return {
    '/stats': () => ok(liveStats),
    '/automod/queue': () => ok(queue.map((item) => ({ ...item }))),
    '/integrations/status': () =>
      ok([
        {
          provider: 'twitch',
          connected: true,
          accountName: 'Stoney_Eagle',
          needsReauth: false,
          grantedScopeSets: [],
          capabilities: {},
          loginOnly: false,
        },
        {
          provider: 'kick',
          connected: false,
          accountName: null,
          needsReauth: false,
          grantedScopeSets: [],
          capabilities: {},
          loginOnly: false,
        },
        {
          provider: 'spotify',
          connected: true,
          accountName: 'stoney',
          needsReauth: true,
          grantedScopeSets: [],
          capabilities: {},
          loginOnly: false,
        },
      ]),
    '/bot/status': () =>
      ok({
        connected: true,
        login: 'nomercybot_',
        displayName: 'NoMercyBot_',
        profileImageUrl: null,
      }),
    '/activity': () =>
      ok([
        {
          id: 'e1',
          type: 'channel.follow',
          userId: 'u9',
          username: 'StanLeFresh',
          data: null,
          timestamp: '2026-10-13T09:00:00Z',
        },
      ]),
    '/action-required': () =>
      ok([
        {
          id: 'a1',
          titleKey: 'nothing.known',
          messageKey: 'nothing.known',
          deepLinkRoute: '/app/settings',
          severity: 'warning',
        },
      ]),
    '/moderation/shield': () => ok({ enabled: false }),
  } as const satisfies Record<string, () => Answer | Promise<Answer>>;
}

function answer(
  method: string,
  path: string,
  options: Options | undefined,
): Answer | Promise<Answer> {
  calls.push({
    method,
    path,
    body: options?.body,
  });

  if (path.endsWith('/bot/setup') && options?.params?.path?.channelId === 'k1')
    return ok({ choice: kick.choice });

  const match = Object.keys(answers).find((suffix) => path.endsWith(suffix));

  return match
    ? answers[match]!()
    : ok(null);
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => answer('GET', path, options),
    POST: async (path: string, options?: Options) => {
      calls.push({
        method: 'POST',
        path,
        body: options?.body,
      });

      if (resolveFails)
        return refused();

      const itemId: unknown = options?.params?.path?.queueItemId;

      queue = queue.filter((item) => item.id !== itemId);

      return { response: { status: 200, ok: true } };
    },
  },
}));

// The Kick channel beside the Twitch one: null while the person has none.
const kick = vi.hoisted(() => ({ choice: undefined as string | null | undefined }));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => {
    const twitchRow = {
      kind: 'own',
      provider: 'twitch',
      channelId: 'c1',
    };
    const kickRow = {
      kind: 'own',
      provider: 'kick',
      channelId: 'k1',
    };

    return {
      channelId: ref('c1'),
      current: ref(twitchRow),
      channels: ref(kick.choice === undefined
        ? [twitchRow]
        : [twitchRow, kickRow]),
    };
  },
}));

// The held action keys; null holds every key but replay (its tooltip needs the app's provider).
const access = vi.hoisted(() => ({ held: null as string[] | null }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean =>
      access.held === null
        ? key !== 'dashboard:replay'
        : access.held.includes(key),
  }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  access.held = null;
  kick.choice = undefined;
  calls.length = 0;

  queue = [
    heldMessage('q1', 'sample_viewer', 'what the heck'),
    heldMessage('q2', 'DukaSoft', 'buy followers here'),
  ];

  answers = freshAnswers();
  resolveFails = false;
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
});

function makeRouter(): Router {
  const blank = { template: '<div />' };

  return createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app',
        name: 'dashboard-home',
        component: blank,
      },
      {
        path: '/app/chat',
        name: 'dashboard-chat',
        component: blank,
      },
      {
        path: '/app/settings/integrations',
        name: 'dashboard-settings-integrations',
        component: blank,
      },
      {
        path: '/app/stream',
        name: 'dashboard-stream',
        component: blank,
      },
      {
        path: '/app/bot-guide',
        name: 'dashboard-bot-guide',
        component: blank,
      },
    ],
  });
}

async function open(): Promise<void> {
  const router = makeRouter();

  await router.push('/app');

  mounted = mount(HomeView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        router,
        [
          VueQueryPlugin,
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) },
        ],
      ],
    },
  });

  await settle();
}

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

const text = (): string => document.body.textContent ?? '';
const panel = (title: string): HTMLElement =>
  [...document.body.querySelectorAll<HTMLElement>('[data-slot="panel-card"]')].find((card) =>
    card.querySelector('h2')?.textContent?.includes(title),
  ) as HTMLElement;
const rowOf = (name: string): HTMLElement =>
  [...panel('Review queue').querySelectorAll<HTMLElement>('[data-queue-item]')].find((row) =>
    row.textContent?.includes(name),
  ) as HTMLElement;
const buttonIn = (root: HTMLElement, label: string): HTMLButtonElement =>
  [...root.querySelectorAll<HTMLButtonElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  ) as HTMLButtonElement;
const resolves = (): Call[] =>
  calls.filter((call) => call.method === 'POST' && call.path.endsWith('/resolve'));

const guideCard = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-slot="bot-guide-card"]');
const botSetup = (choice: string | null) => () =>
  ok({ choice, ownAccount: { twitchUserId: '1', login: 'streamer' } });

describe('HomeView: who speaks in chat', () => {
  it('shows one card that opens the guide while nothing is chosen', async () => {
    answers['/bot/setup'] = botSetup(null);

    await open();

    expect(guideCard()?.textContent).toContain('Pick who speaks in your chat');
    expect(guideCard()?.querySelector('a')?.getAttribute('href')).toBe('/app/bot-guide');
  });

  it('shows no card once a choice is stored', async () => {
    answers['/bot/setup'] = botSetup('own');

    await open();

    expect(calls.some((call) => call.path.endsWith('/bot/setup'))).toBe(true);
    expect(guideCard()).toBeNull();
  });

  it('shows no card to a person who may not choose the bot', async () => {
    access.held = ['dashboard:read', 'channelbot:read'];
    answers['/bot/setup'] = botSetup(null);

    await open();

    expect(guideCard()).toBeNull();
  });

  it('asks who speaks on Kick once Twitch has a choice', async () => {
    answers['/bot/setup'] = botSetup('own');
    kick.choice = null;

    await open();

    expect(guideCard()?.textContent).toContain('Pick who speaks in your Kick chat');
    expect(guideCard()?.querySelector('a')?.getAttribute('href')).toBe('/app/bot-guide?on=kick');
  });

  it('asks for Twitch first while neither has a choice', async () => {
    answers['/bot/setup'] = botSetup(null);
    kick.choice = null;

    await open();

    expect(document.body.querySelectorAll('[data-slot="bot-guide-card"]')).toHaveLength(1);
    expect(guideCard()?.querySelector('a')?.getAttribute('href')).toBe('/app/bot-guide');
  });

  it('shows no Kick card once Kick has a choice', async () => {
    answers['/bot/setup'] = botSetup('own');
    kick.choice = 'shared';

    await open();

    expect(guideCard()).toBeNull();
  });
});

describe('HomeView gating', () => {
  it('shows only the panels whose read key is held, and no allow or deny without resolve', async () => {
    access.held = ['dashboard:read', 'moderation:queue:read'];

    await open();

    expect(text()).toContain('Review queue');
    expect(text()).not.toContain('Connections');
    expect(rowOf('sample_viewer').querySelector('[data-queue-actions]')).toBeNull();
  });

  it('hides the review queue without its read key', async () => {
    access.held = ['dashboard:read', 'integration:read'];

    await open();

    expect(text()).not.toContain('Review queue');
    expect(text()).toContain('Connections');
  });

  it('shows allow and deny with the resolve key', async () => {
    await open();

    expect(rowOf('sample_viewer').querySelector('[data-queue-actions]')).not.toBeNull();
  });
});

describe('HomeView', () => {
  it('shows a live stream: the live badge, the stream line and the held messages to review', async () => {
    await open();

    expect(text()).toContain('Live on Twitch');
    expect(text()).toContain('20viewers');
    expect(text()).toContain('346followers');
    expect(panel('Review queue').textContent).toContain('2 waiting');
    expect(rowOf('sample_viewer').textContent).toContain('what the heck');
    expect(rowOf('DukaSoft').textContent).toContain('buy followers here');
    expect(panel('Happening now').textContent).toContain('StanLeFresh');
    expect(panel('Happening now').textContent).toContain('Followed');
    expect(document.body.querySelector('a[href="/app/chat"]')?.textContent).toContain('Open chat');
  });

  it('writes the viewer and follower counts with thousands separators', async () => {
    const before = { viewerCount: liveStats.viewerCount, followerCount: liveStats.followerCount };

    Object.assign(liveStats, { viewerCount: 1058, followerCount: 1260 });

    try {
      await open();

      expect(text()).toContain('1,058viewers');
      expect(text()).toContain('1,260followers');
    } finally {
      Object.assign(liveStats, before);
    }
  });

  // Owner 2026-12-12 "bad ui": a held row named nobody's reason and no time, so a moderator could not judge it.
  it('says why each held message waits and how long ago it was held', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-10-13T10:05:00Z'));

    queue = [
      heldMessage('q1', 'sample_viewer', 'what the heck'),
      {
        ...heldMessage('q2', 'DukaSoft', 'buy followers here'),
        source: 'suspicioususer',
        autoModCategory: null,
      },
    ];

    await open();

    expect(rowOf('sample_viewer').textContent).toContain('AutoMod: swearing');
    expect(rowOf('sample_viewer').textContent).toContain('5 minutes ago');
    expect(rowOf('DukaSoft').textContent).toContain('Twitch marked this chatter as suspicious');
    expect(rowOf('DukaSoft').textContent).not.toContain('AutoMod');
  });

  it('says a chat filter line is held only when the message really left chat', async () => {
    const filtered = (id: string, name: string) => ({
      ...heldMessage(id, name, 'buy followers here'),
      source: 'chatfilter',
      autoModCategory: null,
    });

    queue = [
      { ...filtered('q1', 'removed_viewer'), removedFromChat: true },
      { ...filtered('q2', 'flagged_viewer'), removedFromChat: false },
      filtered('q3', 'older_viewer'),
    ];

    await open();

    expect(rowOf('removed_viewer').textContent).toContain('A chat filter held it');
    expect(rowOf('flagged_viewer').textContent).toContain('A chat filter flagged it, still in chat');
    expect(rowOf('older_viewer').textContent).toContain('A chat filter caught it');
  });

  it('titles the page Home and puts the live stream line on its own row under the title', async () => {
    // The uptime ticks every second; a frozen clock keeps a slow machine from reading 1:02:06.
    vi.useFakeTimers({ toFake: ['Date'] });
    await open();

    const title = document.body.querySelector('h1');
    const line = document.body.querySelector('[data-slot="stream-line"]');
    const bold = [...(line?.querySelectorAll('b') ?? [])].map((item) => item.textContent);

    expect(title?.textContent).toBe('Home');
    expect(text()).not.toContain('Hi,');

    const items = [...(line?.querySelectorAll('li') ?? [])].map((item) =>
      [...item.children].map((part) =>
        part.textContent?.trim()).filter(Boolean).join(' '));

    expect(items).toEqual([
      '1:02:05 live',
      '20 viewers',
      '346 followers',
      'Software and Game Development',
    ]);

    expect(bold).toEqual(['1:02:05', '20', '346']);

    expect(document.body.querySelector('header h1')?.parentElement?.contains(line ?? null)).toBe(
      false,
    );
  });

  // Owner 2026-10-14: "updates are not LIVE LIVE". The uptime stood still between fetches.
  it('counts the uptime on every second without a new fetch', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] });
    await open();

    const statsReads = (): number => calls.filter((call) => call.path.endsWith('/stats')).length;
    const before = statsReads();
    const bold = (): string | null | undefined =>
      document.body.querySelector('[data-slot="stream-line"] b')?.textContent;

    expect(bold()).toBe('1:02:05');

    vi.advanceTimersByTime(5000);
    await flushPromises();
    vi.useRealTimers();

    expect(bold()).toBe('1:02:10');
    expect(statsReads()).toBe(before);
  });

  it('leaves the category out of the live line when the bot returns none', async () => {
    answers['/stats'] = () => ok({ ...liveStats, gameName: null });
    await open();

    const line = document.body.querySelector('[data-slot="stream-line"]');

    expect(line?.querySelectorAll('li')).toHaveLength(3);
    expect(line?.textContent).not.toContain('Software');
  });

  // Stoney 2026-11-13: on a phone the whole page scrolled sideways, because the uptime, viewers,
  // followers and category did not fit one 400 px line. The line wraps, and a long category
  // truncates inside the line width instead of widening the page.
  it('wraps the live line and keeps a long category inside the line on a phone', async () => {
    await open();

    const line = document.body.querySelector('[data-slot="stream-line"]');
    const category = line?.querySelector('[title]');

    expect(line?.classList).toContain('flex-wrap');
    expect(line?.classList).toContain('min-w-0');
    expect(category?.classList).toContain('max-w-full');
    expect(category?.querySelector('[data-category-name]')?.classList).toContain('truncate');
  });

  it('shows when the last stream ended and how long it ran while offline', async () => {
    answers['/stats'] = () =>
      ok({
        ...liveStats,
        isLive: false,
        uptime: null,
        platformsLive: [],
      });

    answers['/analytics/streams'] = () =>
      ok([
        {
          streamId: 's1',
          title: 'Building the bot',
          gameName: 'Software and Game Development',
          startedAt: '2026-10-10T17:28:00Z',
          endedAt: '2026-10-10T21:40:00Z',
          durationSeconds: 15120,
          peakViewers: 20,
        },
      ]);

    await open();

    const line = document.body.querySelector('[data-slot="stream-line"]');

    expect(line?.textContent).toMatch(/^Last stream ended .+ · 4 hr 12 min$/);
    expect(line?.textContent).not.toContain('viewers');
  });

  it('claims neither live nor offline until the stream stats arrive', async () => {
    answers['/stats'] = () => new Promise<Answer>(() => undefined);
    await open();

    expect(document.body.textContent).not.toContain('Offline');
    expect(document.body.textContent).not.toContain('Live on');
    expect(document.body.querySelector('[data-slot="stream-line"]')).toBeNull();
  });

  it('shows no stream line while offline when the bot has no finished stream to report', async () => {
    answers['/stats'] = () =>
      ok({
        ...liveStats,
        isLive: false,
        uptime: null,
        platformsLive: [],
      });

    answers['/analytics/streams'] = () => ok([]);
    await open();

    expect(document.body.querySelector('[data-slot="stream-line"]')).toBeNull();
  });

  it('shows each happening row with its icon, readable detail and weekday plus 24h time', async () => {
    const at = (type: string, username: string | null, data: unknown) => ({
      id: `${type}-${username}`,
      type,
      userId: 'u1',
      username,
      data: JSON.stringify(data),
      timestamp: '2026-10-10T21:15:00',
    }) as const satisfies Record<string, unknown>;

    answers['/activity'] = () =>
      ok([
        at('channel.subscription.end', 'night_light90', { tier: '1000', isGift: true }),
        at('channel.raid.out', null, { user: 'JeroenLabs', viewers: '16' }),
        at('channel.raid', 'CptTree', { viewers: 6 }),
        at('channel.subscription.gift', 'Gifter', { giftCount: 5, tier: '1000' }),
        at('channel.something.new', 'Odd', null),
        at('channel.raid.start', null, { user: 'JeroenLabs', viewers: '16' }),
        { ...at('channel.raid', 'LinkedRaider', { viewers: 3 }), twitchUserId: '42' },
        { ...at('channel.raid.out', 'Target', { user: 'Target', viewers: '9' }), twitchUserId: '43' },
      ]);

    await open();

    const rows: HTMLElement[] = [
      ...panel('Happening now').querySelectorAll<HTMLElement>('[data-activity-row]'),
    ];
    const lines = rows.map((row) => row.textContent ?? '');

    expect(lines[0]).toContain('night_light90');
    expect(lines[0]).toContain('Twitch gift sub ended · Tier 1');
    expect(lines[0]).toMatch(/Sat,? 21:15/);
    expect(lines[1]).toContain('You raided JeroenLabs');
    expect(lines[1]).toContain('16 viewers went along');
    expect(lines[2]).toContain('CptTree raided you');
    expect(lines[2]).toContain('6 viewers');
    expect(lines[3]).toContain('Gifted 5 Twitch subs · Tier 1');
    expect(lines[4]).toContain('Channel event');
    expect(lines[5]).toContain('Raid to JeroenLabs starting');
    expect(lines[5]).toContain('16 viewers');

    // The linked-name path keeps the spaces around the name: Vue trims a space at the edge of a tag.
    expect(lines[6]).toContain('LinkedRaider raided you');
    expect(lines[7]).toContain('You raided Target');
    expect(lines.join(' ')).not.toContain('channel.');

    for (const row of rows) {
      expect(row.querySelector('svg')).not.toBeNull();
    }

    // No events page exists yet, so no "All events" link points somewhere else.
    expect(panel('Happening now').textContent).not.toContain('All events');
  });

  it('shows an offline stream: no live badge, the offline reason in the queue and the last stream', async () => {
    answers['/stats'] = () =>
      ok({
        ...liveStats,
        isLive: false,
        uptime: null,
        platformsLive: [],
      });

    queue = [];
    await open();

    expect(text()).toContain('Offline');
    expect(text()).not.toContain('Live on');

    expect(panel('Review queue').textContent).toContain(
      'Held messages and spam checks show up here during a stream.',
    );

    expect(panel('Last stream').textContent).toContain('StanLeFresh');
  });

  it('allows a held message at once: it leaves the queue and the server gets approve', async () => {
    await open();

    buttonIn(rowOf('sample_viewer'), 'Allow').click();
    await settle();

    expect(resolves()).toHaveLength(1);
    expect(resolves()[0]!.body).toEqual({ action: 'approve' });
    expect(rowOf('sample_viewer')).toBeUndefined();
    expect(panel('Review queue').textContent).toContain('1 waiting');
  });

  it('holds a deny for the undo time, so Undo means nothing reached Twitch', async () => {
    await open();
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

    buttonIn(rowOf('DukaSoft'), 'Deny').click();
    await flushPromises();
    expect(resolves()).toHaveLength(0);
    expect(text()).toContain('Denied');

    buttonIn(panel('Review queue'), 'Undo').click();
    await flushPromises();
    vi.advanceTimersByTime(DEFAULT_UNDO_MS + 1000);
    await flushPromises();

    expect(resolves()).toHaveLength(0);
    expect(rowOf('DukaSoft')).toBeDefined();
  });

  it('sends a deny once the undo time has passed, and the message leaves the queue', async () => {
    await open();
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

    buttonIn(rowOf('DukaSoft'), 'Deny').click();
    await flushPromises();
    vi.advanceTimersByTime(DEFAULT_UNDO_MS);
    await flushPromises();
    vi.useRealTimers();
    await settle();

    expect(resolves()).toHaveLength(1);
    expect(resolves()[0]!.body).toEqual({ action: 'deny' });
    expect(rowOf('DukaSoft')).toBeUndefined();
  });

  it('sends a waiting deny when the page is refreshed, so the message stays denied', async () => {
    await open();
    buttonIn(rowOf('DukaSoft'), 'Deny').click();
    await flushPromises();
    expect(resolves()).toHaveLength(0);

    window.dispatchEvent(new Event('pagehide'));
    await settle();

    expect(resolves()).toHaveLength(1);
    expect(resolves()[0]!.body).toEqual({ action: 'deny' });
    expect(rowOf('DukaSoft')).toBeUndefined();
  });

  it('puts a message back and reports it when the server refuses the resolve', async () => {
    resolveFails = true;
    await open();

    buttonIn(rowOf('sample_viewer'), 'Allow').click();
    await settle();

    expect(rowOf('sample_viewer')).toBeDefined();
    expect(useSaveErrorsStore().items).toHaveLength(1);
  });

  it('says why the review queue is missing when the server refuses it', async () => {
    answers['/automod/queue'] = refused;
    await open();

    expect(panel('Review queue').querySelector('[data-slot="panel-error"]')?.textContent).toContain(
      'The review queue could not load.',
    );
  });

  it('shows each connection as it is: connected, not connected, or needing a new sign-in', async () => {
    await open();
    const connections = panel('Connections').textContent ?? '';

    expect(connections).toContain('Stoney_Eagle');
    expect(connections).toContain('Not connected');
    expect(connections).toContain('Sign in again');
    expect(connections).toContain('NoMercyBot_');
  });
});
