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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { watch, type Ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { i18n } from '@/i18n';

import componentWords from '../../components/i18n/en.json';
import MeView from '../MeView.vue';
import en from '../i18n/en.json';

type Options = { params?: { path?: Record<string, string> } };
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const requested: string[] = [];
let answers: Record<string, () => Answer> = {};

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });
const refused = (status: number): Answer => ({
  error: { status: 'error' },
  response: { status, ok: false },
});

const summary = {
  firstSeenAt: '2026-01-02T10:00:00Z',
  lastSeenAt: '2026-10-14T10:00:00Z',
  totalMessages: 1204,
  totalCommandsUsed: 37,
  totalSongRequests: 9,
  pointsEnabled: true,
  balance: 560,
  songRequestsEnabled: true,
  followedAt: '2026-02-03T10:00:00Z',
  subTier: '1000',
  isSubscribed: true,
  isLive: true,
};

const song = (position: number, trackName: string) => ({
  position,
  trackName,
  artist: 'M83',
  imageUrl: null,
  durationMs: 200000,
  code: `c${position}`,
}) as const satisfies Record<string, unknown>;

const watched: (string | null)[] = [];

vi.mock('@/realtime/useViewerMusicLive', () => ({
  useViewerMusicLive: (id: Ref<string | null>) => {
    watch(id, (value) => watched.push(value), { immediate: true });
  },
}));

vi.mock('@/api/client', () => ({
  client: {
    GET: vi.fn<(path: string, options?: Options) => Promise<Answer>>(async (path, options) => {
      requested.push(`${path} ${JSON.stringify(options?.params?.path ?? {})}`);
      const match = Object.keys(answers).find((suffix) => path.endsWith(suffix));

      return match
        ? answers[match]!()
        : refused(404);
    }),
  },
}));

function freshAnswers() {
  return {
    '/public/sr/by-channel/{channelName}': () =>
      ok({
        broadcasterId: 'chan-1',
        channelName: 'Stoney_Eagle',
        isAcceptingRequests: true,
        enabledProviders: ['spotify'],
      }),
    '/community/me/standing': () => ok({ standing: 'Subscriber', levelValue: 1 }),
    '/viewer/me': () => ok(summary),
    '/viewer/me/queue': () =>
      ok({
        queueLength: 6,
        songs: [song(1, 'Midnight City'), song(4, 'Strobe')],
      }),
    '/viewer/me/messages': () =>
      ok([
        {
          id: 'm2',
          sentAt: '2026-10-14T09:00:00Z',
          text: 'good night all',
          deletedByModerator: true,
        },
        {
          id: 'm1',
          sentAt: '2026-10-13T09:00:00Z',
          text: 'hello there',
          deletedByModerator: false,
        },
      ]),
  } as const satisfies Record<string, () => Answer>;
}

async function mountPage(): Promise<VueWrapper> {
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', componentWords);
  const router: Router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/me/:channel', component: MeView },
      {
        path: '/me/:channel/chat',
        name: 'viewer-chat',
        component: MeView,
      },
    ],
  });

  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  await router.push('/me/stoney_eagle');
  const wrapper: VueWrapper = mount(MeView, {
    global: {
      plugins: [
        router,
        [VueQueryPlugin, { queryClient }],
        i18n,
      ],
    },
  });

  await flushPromises();

  return wrapper;
}

beforeEach(() => {
  requested.length = 0;
  answers = freshAnswers();
});

afterEach(() => {
  vi.clearAllMocks();
});

describe('the viewer page', () => {
  it('draws through the one viewer page, with the title as its h1', async () => {
    const wrapper = await mountPage();
    const page = wrapper.find('[data-slot="viewer-page"]');

    expect(page.exists()).toBe(true);
    expect(page.find('h1').text()).toBe('Your stats in Stoney_Eagle');
  });

  it('resolves the channel name to its id and reads the viewer tiles from that channel', async () => {
    const wrapper = await mountPage();

    expect(requested[0]).toContain('"channelName":"stoney_eagle"');
    expect(requested.some((r) => r.includes('/viewer/me {') && r.includes('"channelId":"chan-1"'))).toBe(true);

    const tiles = wrapper.get('[data-viewer-stats]').text();

    expect(tiles).toContain('Messages');
    expect(tiles).toContain('1,204');
    expect(tiles).toContain('Commands used');
    expect(tiles).toContain('37');
    expect(tiles).toContain('Points');
    expect(tiles).toContain('560');
    expect(tiles).toContain('Tier 1');
    expect(tiles).not.toContain('Tier 1000');
    expect(tiles).toContain('Live now');
    expect(wrapper.text()).toContain('Your stats in Stoney_Eagle');
  });

  it('lists only the viewer songs with their place in line', async () => {
    const wrapper = await mountPage();
    const queue = wrapper.get('[data-viewer-queue]').text();

    expect(queue).toContain('Midnight City');
    expect(queue).toContain('#1 · next in line');
    expect(queue).toContain('Strobe');
    expect(queue).toContain('#4');
    expect(queue).toContain('6 songs in the whole queue');
  });

  it('hides the points tile when the channel has no points', async () => {
    answers['/viewer/me'] = () => ok({
      ...summary,
      pointsEnabled: false,
      balance: null,
    });

    const wrapper = await mountPage();

    expect(wrapper.get('[data-viewer-stats]').text()).not.toContain('Points');
  });

  it('says so when the viewer has no songs queued', async () => {
    answers['/viewer/me/queue'] = () => ok({ queueLength: 3, songs: [] });
    const wrapper = await mountPage();

    expect(wrapper.get('[data-viewer-queue]').text()).toContain('You have no songs in the queue.');
  });

  it('shows the not-set-up message and asks for no viewer data when the channel is unknown', async () => {
    answers['/public/sr/by-channel/{channelName}'] = () => refused(404);
    const wrapper = await mountPage();

    expect(wrapper.text()).toContain('This channel is not set up here.');
    expect(requested.some((r) => r.includes('/viewer/me'))).toBe(false);
  });

  it('says requests are closed when the channel is not accepting them', async () => {
    answers['/public/sr/by-channel/{channelName}'] = () =>
      ok({
        broadcasterId: 'chan-1',
        channelName: 'Stoney_Eagle',
        isAcceptingRequests: false,
        enabledProviders: ['spotify'],
      });

    const wrapper = await mountPage();

    expect(wrapper.get('[data-queue-closed]').text()).toContain(
      'Song requests are closed right now.',
    );
  });

  it('shows no closed message while the channel accepts requests', async () => {
    const wrapper = await mountPage();

    expect(wrapper.find('[data-queue-closed]').exists()).toBe(false);
  });

  it('says which stats did not load and reads them again on Try again', async () => {
    answers['/viewer/me'] = () => refused(500);
    const wrapper = await mountPage();
    const notice = wrapper.get('[data-viewer-stats-error]');

    expect(wrapper.find('[data-viewer-stats]').exists()).toBe(false);

    answers['/viewer/me'] = () => ok(summary);
    await notice.get('button').trigger('click');
    await flushPromises();

    expect(wrapper.get('[data-viewer-stats]').text()).toContain('1,204');
  });

  it('follows the channel live under its id', async () => {
    await mountPage();

    expect(watched).toContain('chan-1');
  });

  it('lists the viewer own recent messages of this channel without any moderation mark', async () => {
    const wrapper = await mountPage();
    const panel = wrapper.get('[data-viewer-messages]').text();

    expect(requested.some((r) => r.includes('/viewer/me/messages {') && r.includes('"channelId":"chan-1"')))
      .toBe(true);

    expect(panel.indexOf('good night all')).toBeLessThan(panel.indexOf('hello there'));
    expect(panel).not.toMatch(/delet|remov|moderat/i);
  });

  it('says so when the viewer has not written in this channel', async () => {
    answers['/viewer/me/messages'] = () => ok([]);
    const wrapper = await mountPage();

    expect(wrapper.get('[data-viewer-messages]').text()).toContain('You have not sent a message here yet.');
  });
});
