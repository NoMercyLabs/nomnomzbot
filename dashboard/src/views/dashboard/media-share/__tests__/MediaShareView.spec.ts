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
import { defineComponent, h, ref } from 'vue';

import { TooltipProvider } from '@/components/ui/tooltip';
import { i18n } from '@/i18n';
import { merge } from '@/lib/array';

import en from '../i18n/en.json';
import MediaShareView from '../MediaShareView.vue';

type Options = {
  params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
  body?: Record<string, unknown>;
};
type Call = {
  method: string;
  path: string;
  body: Record<string, unknown> | undefined;
};
type Row = Record<string, unknown>;

// The permissions the signed-in person does not hold.
const missing = vi.hoisted(() => ({ keys: [] as string[] }));
const calls: Call[] = [];
let queue: Row[] = [];
let overlayAttached = true;
// What the bot's player read returns; null answers a 404 like a bot without the read.
let playerState: Record<string, unknown> | null = null;
let entryCost = 0;
// Null is a channel that never set a currency up.
let currency: { isEnabled: boolean } | null = null;

const config = {
  isEnabled: true,
  requireApproval: true,
  allowTwitchClips: true,
  allowYouTube: false,
  maxDurationSeconds: 60,
  entryCost: 0,
  maxQueueLength: 10,
  perUserCooldownSeconds: 30,
};

const item = (id: string, status: string) =>
  ({
    id,
    requesterDisplayName: `viewer-${id}`,
    sourceType: 'twitch_clip',
    sourceUrl: `https://clips.example/${id}`,
    title: `Clip ${id}`,
    status,
    durationSeconds: 42,
    requestedAt: '2026-10-01T10:00:00Z',
  }) as const satisfies Row;

const answer = (data: unknown): { data: { data: unknown }; response: { status: number } } => ({
  data: { data },
  response: { status: 200 },
});

// The bot's queue read: one page of the rows, the total and whether more pages follow.
function queuePage(options?: Options) {
  const page = Number(options?.params?.query?.Page ?? 1);
  const size = Number(options?.params?.query?.PageSize ?? 25);

  return {
    data: {
      data: queue.slice((page - 1) * size, page * size),
      total: queue.length,
      hasMore: page * size < queue.length,
    },
    response: { status: 200 },
  } as const;
}

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => !missing.keys.includes(key),
  }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => {
      if (path.endsWith('/overlays/required'))
        return answer([{ key: 'media_share', widget: { isAttached: overlayAttached } }]);

      if (path.endsWith('/player')) {
        return playerState === null
          ? { error: {}, response: { status: 404 } }
          : answer(playerState);
      }

      if (path.endsWith('/economy/config'))
        return answer(currency);

      return path.endsWith('/config')
        ? answer({ ...config, entryCost })
        : queuePage(options);
    },
    POST: async (path: string, options?: Options) => {
      calls.push({
        method: 'POST',
        path,
        body: options?.body,
      });

      return { response: { status: 200 } };
    },
    PUT: async (path: string, options?: Options) => {
      calls.push({
        method: 'PUT',
        path,
        body: options?.body,
      });

      return { response: { status: 200 } };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;
let queries: QueryClient;

beforeEach(() => {
  calls.length = 0;
  missing.keys = [];
  overlayAttached = true;
  playerState = null;
  entryCost = 0;
  currency = null;

  // The volume slider measures itself; jsdom has no ResizeObserver.
  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });

  queue = [
    item('p', 'playing'),
    item('a', 'pending'),
    item('b', 'approved'),
    item('c', 'approved'),
    item('h', 'played'),
  ];

  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(): Promise<void> {
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  // The frame mounts the one TooltipProvider; the page under test needs one above it.
  const framed = defineComponent(() => () => h(TooltipProvider, () =>
    h(MediaShareView)));

  mounted = mount(framed, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

// The row attributes sit on the body of the SummaryRow; the action buttons are beside it, so the row is its parent.
const rowOf = (id: string): HTMLElement => {
  const bodies = [...document.body.querySelectorAll<HTMLElement>('[data-media-share-row]')];
  const body = bodies.find((row) => row.textContent?.includes(`Clip ${id}`));

  return body?.parentElement as HTMLElement;
};

const press = async (root: HTMLElement | Document, selector: string): Promise<void> => {
  root.querySelector<HTMLButtonElement>(selector)?.click();
  await flushPromises();
};

const openMenu = async (row: HTMLElement): Promise<void> => {
  Element.prototype.hasPointerCapture = (): boolean => false;
  Element.prototype.releasePointerCapture = (): void => undefined;
  Element.prototype.scrollIntoView = (): void => undefined;

  row.querySelector<HTMLElement>('[data-action="more"]')!.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }),
  );

  await settle();
};

const menuItem = (action: string): HTMLElement | null =>
  document.body.querySelector<HTMLElement>(`[role="menuitem"][data-action="${action}"]`);

const openSettings = async (): Promise<void> => {
  await press(document, '[data-action="open-settings"]');
  await settle();
};

describe('Media share page', () => {
  it('approves a pending item with the approve endpoint', async () => {
    await open();
    await press(rowOf('a'), '[data-action="approve"]');

    expect(calls).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/media-share/{id}/approve',
        body: undefined,
      },
    ]);
  });

  it('rejects a pending item and skips an approved one', async () => {
    await open();
    await press(rowOf('a'), '[data-action="reject"]');
    await press(rowOf('b'), '[data-action="skip"]');

    expect(calls.map((call) => call.path)).toEqual([
      '/api/v{version}/media-share/{id}/reject',
      '/api/v{version}/media-share/{id}/skip',
    ]);
  });

  it('plays an approved item now with one play_now command carrying its id', async () => {
    await open();
    await press(rowOf('c'), '[data-action="play-now"]');
    await settle();

    expect(calls).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/media-share/player/command',
        body: { command: 'play_now', requestId: 'c' },
      },
    ]);
  });

  it('replays a played item with one replay command carrying its id', async () => {
    await open();
    await press(rowOf('h'), '[data-action="replay"]');
    await settle();

    expect(calls).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/media-share/player/command',
        body: { command: 'replay', requestId: 'h' },
      },
    ]);
  });

  it('offers Replay on skipped history rows but nothing on rejected ones', async () => {
    queue = [item('s', 'skipped'), item('r', 'rejected')];
    await open();

    expect(rowOf('s').querySelector('[data-action="replay"]')).not.toBeNull();
    expect(rowOf('r').querySelectorAll('button')).toHaveLength(0);
  });

  it('gives a played row Replay, Play now and Remove, and fires each one', async () => {
    await open();

    const row = rowOf('h');

    expect(row.querySelector('[data-action="replay"]')).not.toBeNull();
    expect(row.querySelector('[data-action="play-now"]')).not.toBeNull();
    expect(row.querySelector('[data-action="remove"]')).not.toBeNull();
    expect(row.querySelector('[data-action="skip"]')).toBeNull();
    expect(row.querySelector('[data-action="more"]')).toBeNull();

    await press(row, '[data-action="play-now"]');
    await settle();
    await press(row, '[data-action="replay"]');
    await settle();
    await press(row, '[data-action="remove"]');
    await press(document, '[data-confirm-action]');

    expect(calls.map((call) => call.body ?? call.path)).toEqual([
      { command: 'play_now', requestId: 'h' },
      { command: 'replay', requestId: 'h' },
      '/api/v{version}/media-share/{id}/reject',
    ]);
  });

  it('shows the playing item in the player card, and Pause, Skip and Stop drive the overlay', async () => {
    await open();

    const player = document.body.querySelector<HTMLElement>('[data-media-share-player]')!;

    expect(player.querySelector('[data-player-title]')?.textContent).toContain('Clip p');
    expect(player.querySelector('[data-action="toggle-play"]')?.textContent).toContain('Pause');

    await press(player, '[data-action="toggle-play"]');
    await press(player, '[data-action="player-skip"]');
    await press(player, '[data-action="player-stop"]');

    expect(calls.map((call) => call.body ?? call.path)).toEqual([
      { command: 'pause' },
      '/api/v{version}/media-share/{id}/skip',
      { command: 'stop' },
    ]);
  });

  // A Moderator holds media:moderate and not pipelines:write; the item id is only for a pipeline step.
  it('gives a Moderator every player control, Play now and Replay, and no item id to copy', async () => {
    missing.keys = ['pipelines:write'];
    await open();

    const player = document.body.querySelector<HTMLElement>('[data-media-share-player]')!;

    expect(player.querySelector('[data-action="player-skip"]')).not.toBeNull();
    expect(player.querySelector('[data-player-volume]')).not.toBeNull();
    expect(rowOf('h').querySelector('[data-action="replay"]')).not.toBeNull();
    expect(document.body.querySelector('[data-copy-link]')).toBeNull();

    await press(player, '[data-action="toggle-play"]');
    await press(player, '[data-action="player-stop"]');
    await press(rowOf('c'), '[data-action="play-now"]');

    expect(calls.map((call) => call.body)).toEqual([
      { command: 'pause' },
      { command: 'stop' },
      { command: 'play_now', requestId: 'c' },
    ]);
  });

  it('shows what plays without any control to a person who may only look', async () => {
    missing.keys = ['media:moderate'];
    await open();

    const player = document.body.querySelector<HTMLElement>('[data-media-share-player]')!;

    expect(player.querySelector('[data-player-title]')?.textContent).toContain('Clip p');
    expect(player.querySelector('[data-player-controls]')).toBeNull();
    expect(document.body.querySelector('[data-action="play-now"]')).toBeNull();
    expect(document.body.querySelector('[data-action="replay"]')).toBeNull();
  });

  it('loads the older history on Show more, and counts all of it', async () => {
    const history = Array.from({ length: 130 }, (_entry, index) =>
      item(`h${index}`, 'played'));

    // slice(): merge returns a readonly tuple and the queue is a list the fake reads.
    queue = merge([item('a', 'pending')], history).slice();
    await open();

    const shown = (): number => document.body.querySelectorAll('[data-media-share-row]').length;
    const heading = document.body.querySelector('[data-queue-section="history"] h3');

    expect(rowOf('a')).toBeDefined();
    expect(shown()).toBe(100);
    expect(heading?.textContent).toContain('130');

    await press(document, '[data-slot="show-more"]');
    await settle();

    expect(shown()).toBe(131);
    expect(document.body.querySelector('[data-slot="show-more"]')).toBeNull();
  });

  it('copies the id of a queued item for the pipeline step', async () => {
    const writeText = vi.fn<(text: string) => Promise<void>>(async () => undefined);

    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    await open();
    await press(rowOf('b'), '[data-copy-link]');

    expect(writeText).toHaveBeenCalledWith('b');
  });

  it('speaks of a refund only for an item that has not been on stream', async () => {
    await open();
    await press(rowOf('c'), '[data-action="remove"]');
    await settle();
    expect(document.body.textContent).toContain('are refunded');

    mounted?.unmount();
    await open();
    await press(rowOf('h'), '[data-action="remove"]');
    await settle();
    expect(document.body.textContent).toContain(en.dashboard.mediaShare.remove.title);
    expect(document.body.textContent).not.toContain('refunded');
  });

  it('reads the player on load: time, length and the stream volume', async () => {
    // Paused: a playing clip ticks forward each second, which made this read 1:06 on a slow run.
    playerState = {
      state: 'paused',
      requestId: 'p',
      title: 'Clip p',
      sharerName: 'viewer',
      thumbnailUrl: null,
      positionSeconds: 65,
      durationSeconds: 200,
      volume: 40,
    };

    await open();

    const player = document.body.querySelector<HTMLElement>('[data-media-share-player]')!;

    expect(player.querySelector('[data-player-time]')?.textContent?.replace(/\s+/g, ' ').trim())
      .toBe('1:05 / 3:20');

    expect(player.querySelector('[data-player-volume] [role="slider"]')?.getAttribute('aria-valuenow'))
      .toBe('40');

    expect(player.querySelector('[data-player-seek] [role="slider"]')?.getAttribute('aria-valuemax'))
      .toBe('200');
  });

  it('seeks the overlay to the place the streamer picks', async () => {
    playerState = {
      state: 'playing',
      requestId: 'p',
      title: 'Clip p',
      sharerName: 'viewer',
      thumbnailUrl: null,
      positionSeconds: 10,
      durationSeconds: 200,
      volume: 40,
    };

    await open();

    const thumb = document.body.querySelector<HTMLElement>('[data-player-seek] [role="slider"]')!;

    thumb.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', bubbles: true }));
    await settle();

    expect(calls.map((call) => call.body)).toEqual([{ command: 'seek', positionSeconds: 200 }]);
  });

  it('starts an idle player with Play when items are approved', async () => {
    queue = [item('b', 'approved')];
    await open();

    const player = document.body.querySelector<HTMLElement>('[data-media-share-player]')!;

    expect(player.querySelector('[data-player-title]')).toBeNull();
    expect(player.querySelector('[data-action="player-skip"]')).toBeNull();

    await press(player, '[data-action="toggle-play"]');

    expect(calls).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/media-share/player/command',
        body: { command: 'play' },
      },
    ]);
  });

  it('says nothing plays on stream while the media share source is not loaded in OBS', async () => {
    overlayAttached = false;
    await open();

    expect(document.body.querySelector('[data-player-overlay-missing]')?.textContent)
      .toContain('not loaded in OBS');
  });

  it('shows no overlay warning once the media share source is loaded', async () => {
    await open();

    expect(document.body.querySelector('[data-player-overlay-missing]')).toBeNull();
  });

  it('disables Play and says why when nothing is approved', async () => {
    queue = [item('a', 'pending')];
    await open();

    const player = document.body.querySelector<HTMLElement>('[data-media-share-player]')!;

    expect(player.querySelector<HTMLButtonElement>('[data-action="toggle-play"]')?.disabled).toBe(true);
    expect(player.querySelector('[data-player-reason]')?.textContent).toContain('Approve an item');
  });

  it('offers play now on the first approved item too and no approve on an approved one', async () => {
    await open();

    expect(rowOf('b').querySelector('[data-action="play-now"]')).not.toBeNull();
    expect(rowOf('b').querySelector('[data-action="approve"]')).toBeNull();
  });

  it('removes an approved item only after the confirm, with the reject endpoint', async () => {
    await open();
    await press(rowOf('c'), '[data-action="remove"]');

    expect(calls).toEqual([]);

    await press(document, '[data-confirm-action]');

    expect(calls.map((call) => call.path)).toEqual(['/api/v{version}/media-share/{id}/reject']);
  });

  it('moves an approved item down from the more menu', async () => {
    await open();
    await openMenu(rowOf('b'));

    expect(menuItem('up')).not.toBeNull();
    expect(menuItem('up')!.hasAttribute('data-disabled')).toBe(true);

    menuItem('down')!.click();
    await settle();

    expect(calls).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/media-share/{id}/reorder',
        body: { position: 2 },
      },
    ]);
  });

  it('groups the queue into waiting, up next and history, and a played row offers four controls', async () => {
    await open();

    const sections = [...document.body.querySelectorAll<HTMLElement>('[data-queue-section]')];

    expect(rowOf('p')).toBeUndefined();

    expect(sections.map((section) => section.dataset.queueSection)).toEqual([
      'pending',
      'approved',
      'history',
    ]);

    expect(rowOf('h').querySelectorAll('button')).toHaveLength(4);
  });

  it('keeps the settings out of the page until the Settings button opens them', async () => {
    await open();

    expect(document.body.querySelector('[data-media-share-settings]')).toBeNull();

    await openSettings();

    expect(document.body.querySelector('[data-media-share-settings]')).not.toBeNull();
  });

  it('reaches a number field from a press on its row text, and names the field by that text', async () => {
    await open();
    await openSettings();

    const field = document.body.querySelector<HTMLInputElement>('[data-field="maxQueueLength"]');
    const reached = vi.fn<() => void>();

    field!.addEventListener('click', reached);

    const title = [...document.body.querySelectorAll<HTMLElement>('[data-slot="summary-row-title"]')]
      .find((node) => node.textContent?.trim() === en.dashboard.mediaShare.config.maxQueueLength);

    title!.click();

    expect(reached).toHaveBeenCalledTimes(1);
    const labelText = field!.labels?.[0]?.textContent;

    expect(labelText).toContain(en.dashboard.mediaShare.config.maxQueueLength);
  });

  // Owner 2026-11-19: Save sticks to the bottom of the scroll area and is primary only while a change waits.
  it('keeps the settings Save in a sticky footer and primary only while a change waits', async () => {
    await open();
    await openSettings();

    const save = (): HTMLButtonElement =>
      document.body.querySelector<HTMLButtonElement>('[data-action="save"]')!;
    const footer = save().closest('footer');

    expect(footer?.classList.contains('sticky')).toBe(true);
    expect(footer?.classList.contains('bottom-0')).toBe(true);
    expect(save().dataset.variant).toBe('outline');

    const field = document.body.querySelector<HTMLInputElement>('[data-field="maxQueueLength"]');

    field!.value = '25';
    field!.dispatchEvent(new Event('input'));
    await flushPromises();

    expect(save().dataset.variant).toBe('default');
  });

  it('says why a price does not work while the channel currency is off', async () => {
    entryCost = 100;
    currency = { isEnabled: false };
    await open();
    await openSettings();

    const notice = document.body.querySelector<HTMLElement>('[data-media-share-currency-off]');

    expect(notice?.textContent).toContain('currency is switched off');
  });

  it('shows no currency warning when the price can be charged', async () => {
    entryCost = 100;
    currency = { isEnabled: true };
    await open();
    await openSettings();

    expect(document.body.querySelector('[data-media-share-currency-off]')).toBeNull();
  });

  it('saves the whole config with the changed value', async () => {
    await open();
    await openSettings();

    const field = document.body.querySelector<HTMLInputElement>('[data-field="maxQueueLength"]');

    field!.value = '25';
    field!.dispatchEvent(new Event('input'));
    await flushPromises();
    await press(document, '[data-action="save"]');

    expect(calls).toEqual([
      {
        method: 'PUT',
        path: '/api/v{version}/media-share/config',
        body: { ...config, maxQueueLength: 25 },
      },
    ]);
  });

  it('keeps a typed setting through a later read, which updates the other fields', async () => {
    currency = { isEnabled: true };
    await open();
    await openSettings();

    const field = document.body.querySelector<HTMLInputElement>('[data-field="maxQueueLength"]');

    field!.value = '25';
    field!.dispatchEvent(new Event('input'));
    entryCost = 50;
    await queries.invalidateQueries();
    await settle();
    await press(document, '[data-action="save"]');

    expect(calls.map((call) => call.body)).toEqual([
      {
        ...config,
        maxQueueLength: 25,
        entryCost: 50,
      },
    ]);
  });

  it.each(['maxDurationSeconds', 'maxQueueLength'])('does not send a %s below 1 and says so', async (key) => {
    await open();
    await openSettings();

    const field = document.body.querySelector<HTMLInputElement>(`[data-field="${key}"]`)!;

    field.value = '0';
    field.dispatchEvent(new Event('input'));
    await flushPromises();
    await press(document, '[data-action="save"]');

    expect(field.min).toBe('1');
    expect(field.getAttribute('aria-invalid')).toBe('true');

    expect(field.closest('[data-slot="field"]')?.querySelector('[data-slot="field-error"]')?.textContent)
      .toContain('1 or more');

    expect(calls).toEqual([]);
  });

  it('still saves a cost of 0, which means free', async () => {
    entryCost = 100;
    currency = { isEnabled: true };
    await open();
    await openSettings();

    const field = document.body.querySelector<HTMLInputElement>('[data-field="entryCost"]')!;

    field.value = '0';
    field.dispatchEvent(new Event('input'));
    await flushPromises();
    await press(document, '[data-action="save"]');

    expect(calls.map((call) => call.body?.entryCost)).toEqual([0]);
  });

  it('saves subscribers only as the one eligibility rule the bot enforces', async () => {
    await open();
    await openSettings();

    const rule = document.body.querySelector<HTMLElement>('[data-field="subOnly"] button');

    expect(rule).not.toBeNull();

    rule!.click();
    await flushPromises();
    await press(document, '[data-action="save"]');

    expect(calls).toEqual([
      {
        method: 'PUT',
        path: '/api/v{version}/media-share/config',
        body: { ...config, eligibilityJson: '{"subOnly":true}' },
      },
    ]);
  });
});
