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

import { onTheWire } from '@/api/__tests__/wire';
import { i18n } from '@/i18n';
import { merge } from '@/lib/array';

import AnalyticsRecaps from '../AnalyticsRecaps.vue';
import en from '../i18n/en.json';
import { pngSize } from '../recapExport';

type Options = { params?: { path?: Record<string, unknown>; query?: Record<string, unknown> } };
type CaptureOptions = {
  width: number;
  height: number;
  pixelRatio: number;
};

const queries: Array<Record<string, unknown> | undefined> = [];

// Recaps a test adds after the three standard ones.
const extra: Record<string, unknown>[] = [];

const recap = (
  id: string,
  day: string,
  title: string,
  size?: { w: number; h: number },
  duration = 10_800,
) => ({
  streamId: id,
  fromAt: `${day}T18:00:00Z`,
  toAt: `${day}T21:00:00Z`,
  updatedAt: `${day}T21:00:00Z`,
  outputWidth: size?.w,
  outputHeight: size?.h,
  stats: {
    stream: {
      id,
      startedAt: `${day}T18:00:00Z`,
      endedAt: `${day}T21:00:00Z`,
      title,
      game: 'Celeste',
    },
    channel: { name: 'Stoney_Eagle', avatarUrl: 'https://cdn.example/stoney.png' },
    duration,
    peakViewers: 87,
    followers: 4,
    chat: { messages: 900, uniqueChatters: 31 },
  },
}) as const satisfies Record<string, unknown>;

function withoutChannel(kept: ReturnType<typeof recap>) {
  const { channel: _channel, ...stats } = kept.stats;

  return { ...kept, stats };
}

// Newest first, as the server sends them.
const recaps = [
  recap('s2', '2026-10-18', 'Celeste night', { w: 2560, h: 1440 }),
  // A recap kept before the channel metric existed stores no channel.
  withoutChannel(recap('s1', '2026-10-10', 'Older stream')),
  // The 24 hour stream: the longest and the oldest.
  recap('s0', '2026-10-02', 'Longest', undefined, 86_400),
];

// The channel's installed widgets; the recap overlay is the one that listens for raid_recap.show.
const recapWidget = (settings: Record<string, unknown>) => ({
  id: 'w-recap',
  name: 'Stream recap',
  framework: 'vue',
  source: 'gallery',
  isEnabled: true,
  eventSubscriptions: ['raid_recap.show'],
  settings,
}) as const satisfies Record<string, unknown>;

let widgets: Record<string, unknown>[] = [];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => {
      if (path.endsWith('/widgets'))
        return { data: { data: widgets, hasMore: false }, response: { ok: true, status: 200 } };

      queries.push(options?.params?.query);

      return {
        data: {
          data: onTheWire(merge(recaps, extra)),
          total: 3 + extra.length,
          hasMore: false,
        },
        response: { ok: true, status: 200 },
      };
    },
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    current: ref({
      login: 'stoney_eagle',
      displayName: 'Stoney_Eagle',
      profileImageUrl: 'https://cdn.example/current.png',
    }),
  }),
}));

// A PNG whose header states the size the capture was asked for.
const toPng = vi.hoisted(() =>
  vi.fn<(node: HTMLElement, options: CaptureOptions) => Promise<string>>());

vi.mock('html-to-image', () => ({ toPng }));

function pngOf(width: number, height: number): string {
  const bytes = new Uint8Array(24);
  const view = new DataView(bytes.buffer);

  bytes.set([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a], 0);
  bytes.set([0x49, 0x48, 0x44, 0x52], 12);
  view.setUint32(16, width);
  view.setUint32(20, height);

  return `data:image/png;base64,${btoa(String.fromCharCode(...bytes))}`;
}

let mounted: VueWrapper | null = null;
let pinia: Pinia;
const saved: string[] = [];

beforeEach(() => {
  queries.length = 0;
  extra.length = 0;
  saved.length = 0;
  widgets = [recapWidget({})];
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);

  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });

  toPng.mockImplementation(async (_node: HTMLElement, options: CaptureOptions) =>
    pngOf(options.width * options.pixelRatio, options.height * options.pixelRatio));

  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    saved.push(this.href);
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  toPng.mockReset();
});

let router: Router;

async function open(url = '/'): Promise<void> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: { render: () => null } }] });
  await router.push(url);

  mounted = mount(AnalyticsRecaps, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, router, [VueQueryPlugin, { queryClient }]] },
  });

  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

const titles = (): string[] =>
  [...document.body.querySelectorAll('[data-recap-row] td:nth-child(3)')].map((cell) => cell.textContent ?? '');

const headerSort = (key: string): string | null =>
  document.body.querySelector(`[data-sort="${key}"]`)!.closest('th')!.getAttribute('aria-sort');

const rows = (): string[] =>
  [...document.body.querySelectorAll('[data-recap-row]')].map((row) => row.textContent ?? '');

describe('the Recaps tab', () => {
  it('on a phone stacks each recap as a labeled card instead of a wide table cut at the panel edge, and keeps the sort buttons', async () => {
    await open();

    const container = document.body.querySelector('[data-slot="table-container"]')!;
    const table = document.body.querySelector('table[data-slot="table"]')!;
    const head = document.body.querySelector('thead[data-slot="table-header"]')!;
    const cells = [...document.body.querySelectorAll('[data-recap-row] td')];
    const labels = [...document.body.querySelectorAll('[data-recap-row]:first-child [data-cell-label]')]
      .map((label) => label.textContent?.trim());

    expect(container.className).toContain('max-md:overflow-visible');
    expect(table.classList.contains('min-w-176')).toBe(false);
    expect(table.classList.contains('md:min-w-176')).toBe(true);
    expect(cells.every((cell) => cell.hasAttribute('data-stack'))).toBe(true);
    expect(labels).toEqual(['Stream', 'Length', 'Peak', 'Chat']);
    expect(head.className).not.toContain('max-md:hidden');
    expect(head.querySelectorAll('[data-sort]')).toHaveLength(5);
  });

  it('lists the kept recaps from the endpoint, newest first, with date, title and length, and no saved size', async () => {
    await open();

    expect(queries).toEqual([{ Page: 1, PageSize: 100 }]);
    expect(rows()).toHaveLength(3);
    expect(rows()[0]).toContain('Celeste night');
    expect(rows()[0]).toContain('3 hr');
    expect(rows()[1]).toContain('Older stream');
    expect(rows()[2]).toContain('Longest');
    expect(rows().join(' ')).not.toMatch(/\d+ x \d+/);
    expect(document.body.querySelector('[data-sort="size"]')).toBeNull();
  });

  it('counts in its header exactly the recaps it lists', async () => {
    extra.push(recap('s-extra', '2026-10-05', 'Fourth'));
    await open();

    expect(rows()).toHaveLength(4);
    expect(document.body.textContent).toContain('4 recaps kept');
  });

  it('shows a dash, never a zero or an empty cell, for a title and a peak that were never stored', async () => {
    const unknown = recap('s-unknown', '2026-10-05', '');

    extra.push({
      ...unknown,
      stats: {
        ...unknown.stats,
        stream: { ...unknown.stats.stream, title: null },
        peakViewers: null,
      },
    });

    await open();

    // A phone card names each value with a label inside the cell; the value is the text beside it.
    const valueOf = (cell: HTMLTableCellElement): string | undefined => {
      const label = cell.querySelector('[data-cell-label]')?.textContent ?? '';

      return cell.textContent?.slice(label.length).trim();
    };

    const cells = [...document.body.querySelectorAll('[data-recap-row]')]
      .map((row) => [...row.querySelectorAll('td')].map(valueOf))
      .find((row) => row.includes('–'));

    expect(cells?.[2]).toBe('–');
    expect(cells?.[4]).toBe('–');
    expect(cells?.[5]).toBe('900');
  });

  it('shows a dash, never 0, for a length and a chat count that were never stored', async () => {
    const unknown = recap('s-unknown', '2026-10-05', 'No counts');

    extra.push({
      ...unknown,
      stats: {
        ...unknown.stats,
        duration: null,
        chat: null,
      },
    });

    await open();

    const cells = [...document.body.querySelectorAll('[data-recap-row]')]
      .map((row) => [...row.querySelectorAll('td')].map((cell) => cell.textContent ?? ''))
      .find((row) => row.some((text) => text.includes('No counts')));

    expect(cells?.[3]).toContain('–');
    expect(cells?.[5]).toContain('–');
  });

  it('sorts a recap with an unknown peak below every known peak', async () => {
    const unknown = recap('s-unknown', '2026-10-05', 'No samples');

    extra.push({ ...unknown, stats: { ...unknown.stats, peakViewers: null } });
    await open('/?sort=peak&dir=desc');

    expect(titles().at(-1)).toBe('No samples');
  });

  it('shows the peak and the chat lines of each recap', async () => {
    await open();

    expect(rows()[0]).toContain('87');
    expect(rows()[0]).toContain('900');
  });

  it('sorts by length, longest first, and keeps the sort in the URL', async () => {
    await open();
    document.body.querySelector<HTMLButtonElement>('[data-sort="length"]')!.click();
    await flushPromises();

    expect(titles()).toEqual(['Longest', 'Celeste night', 'Older stream']);
    expect(router.currentRoute.value.query).toMatchObject({ sort: 'length', dir: 'desc' });

    document.body.querySelector<HTMLButtonElement>('[data-sort="length"]')!.click();
    await flushPromises();

    expect(titles()[0]).not.toBe('Longest');
    expect(titles()[2]).toBe('Longest');
    expect(router.currentRoute.value.query).toMatchObject({ sort: 'length', dir: 'asc' });
  });

  it('sorts by title from A to Z on the first press, and reads the sort from the URL', async () => {
    await open('/?sort=title&dir=asc');

    expect(titles()).toEqual(['Celeste night', 'Longest', 'Older stream']);
    expect(headerSort('title')).toBe('ascending');
    expect(headerSort('started')).toBe('none');
  });

  it('sorts by date when asked and opens newest first by default', async () => {
    await open();

    expect(headerSort('started')).toBe('descending');

    document.body.querySelector<HTMLButtonElement>('[data-sort="started"]')!.click();
    await flushPromises();

    expect(titles()).toEqual(['Longest', 'Older stream', 'Celeste night']);
  });

  it('gives every sortable column a button and fixes the table layout and the column widths', async () => {
    await open();

    const keys = ['started', 'title', 'length', 'peak', 'chat'];
    const buttons = [...document.body.querySelectorAll('[data-sort]')].map((button) => button.getAttribute('data-sort'));

    expect(buttons).toEqual(keys);
    expect(document.body.querySelector('table[data-slot="table"]')!.className).toContain('table-fixed');

    for (const key of keys.filter((known) => known !== 'title')) {
      const head = document.body.querySelector(`[data-sort="${key}"]`)!.closest('th')!;

      expect(head.className).toMatch(/\bw-\d+\b/);
    }

    const cell = document.body.querySelector('[data-recap-row] td:nth-child(3)')!;

    expect(cell.className).toContain('truncate');
    expect(cell.getAttribute('title')).toBe('Celeste night');
  });

  it('opens a recap drawn by the real raid_recap widget with that recap\'s data', async () => {
    await open();
    document.body.querySelector<HTMLButtonElement>('[data-recap-open]')!.click();
    await flushPromises();
    await new Promise((done) => setTimeout(done, 0));
    await flushPromises();

    const frame = document.body.querySelector<HTMLElement>('[data-recap-frame]')!;

    expect(frame.style.width).toBe('2560px');
    expect(frame.style.height).toBe('1440px');
    expect(frame.querySelector('.recap')).not.toBeNull();
    expect(frame.querySelector('.recap')?.getAttribute('data-layout')).toBe('credits');
    expect(frame.querySelector('.recap')?.getAttribute('data-motion')).toBe('fit');
    expect(frame.querySelector('header.top .live')?.textContent).toContain('Time live');
    expect(frame.querySelectorAll('.roll .track')).toHaveLength(1);
    expect(frame.querySelector('[data-block="streamer"]')).toBeNull();

    expect(frame.querySelector('header.top img.avatar')?.getAttribute('src')).toBe(
      'https://cdn.example/stoney.png',
    );
  });

  it('draws the watermark of a recap that stored no channel from the managed channel', async () => {
    await open();
    const thumbnails = [...document.body.querySelectorAll('[data-recap-row]')].map((row) => row.textContent);

    expect(thumbnails[1]).toContain('S');
    document.body.querySelectorAll<HTMLButtonElement>('[data-recap-open]')[1]!.click();
    await flushPromises();
    await new Promise((done) => setTimeout(done, 0));
    await flushPromises();

    const frame = document.body.querySelector('[data-recap-frame]')!;

    expect(frame.querySelector('[data-block="streamer"]')).toBeNull();
    expect(frame.querySelector('img.avatar')?.getAttribute('src')).toBe('https://cdn.example/current.png');
    expect(frame.querySelector('.channel')?.textContent).toContain('Stoney_Eagle');
  });

  it('saves the PNG at the stored resolution, and 1920 x 1080 for an old recap', async () => {
    await open();
    const openButtons = document.body.querySelectorAll<HTMLButtonElement>('[data-recap-open]');

    openButtons[0]!.click();
    await flushPromises();
    await new Promise((done) => setTimeout(done, 0));
    document.body.querySelector<HTMLButtonElement>('[data-recap-save]')!.click();
    await flushPromises();

    expect(pngSize(saved[0]!)).toEqual({ width: 2560, height: 1440 });

    expect(toPng.mock.calls[0]![1]).toMatchObject({
      width: 2560,
      height: 1440,
      pixelRatio: 1,
    });

    document.body.querySelector<HTMLButtonElement>('[role="dialog"] button[type="button"]')?.click();
    mounted!.unmount();
    document.body.innerHTML = '';
    await open();
    document.body.querySelectorAll<HTMLButtonElement>('[data-recap-open]')[1]!.click();
    await flushPromises();
    await new Promise((done) => setTimeout(done, 0));
    document.body.querySelector<HTMLButtonElement>('[data-recap-save]')!.click();
    await flushPromises();

    expect(pngSize(saved[1]!)).toEqual({ width: 1920, height: 1080 });
  });
});

// A long stream: far more names than a 1080 frame holds at the credits type size.
const longStats = () => {
  const base = recap('s-long', '2026-10-20', 'Marathon');
  const names = (prefix: string, count: number) =>
    Array.from({ length: count }, (_, i) => ({ name: `${prefix}${i + 1}`, count: 100 - i }));

  return {
    ...base,
    stats: {
      ...base.stats,
      subs: { total: 14 },
      gifters: names('gifter', 8),
      selfSubs: ['selfsub1', 'selfsub2'],
      topChatters: names('chatter', 40),
      redemptions: { total: 31, top: names('reward', 10) },
      bits: { total: 500, top: names('cheerer', 3) },
    },
  } as const satisfies Record<string, unknown>;
};

async function openLong(): Promise<void> {
  extra.push(longStats());
  await open('/?sort=started&dir=desc');

  const index = titles().indexOf('Marathon');

  document.body.querySelectorAll<HTMLButtonElement>('[data-recap-open]')[index]!.click();
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

describe('the recap dialog follows the channel recap overlay', () => {
  it('draws the still recap with the theme, the layout and the toggles of the installed recap overlay, every section whole', async () => {
    widgets = [
      recapWidget({
        overlayTheme: 'ink',
        layout: 'credits',
        accentColor: '#ff0066',
        showRedemptions: false,
      }),
    ];

    // jsdom has no layout: the credits column is 3000 px tall at the 1080 frame.
    vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockImplementation(function (this: HTMLElement) {
      return this.classList.contains('credits')
        ? 3000
        : 0;
    });

    vi.spyOn(HTMLElement.prototype, 'clientHeight', 'get').mockImplementation(function (this: HTMLElement) {
      return this.classList.contains('recap')
        ? 1080
        : 0;
    });

    await openLong();

    const frame = document.body.querySelector<HTMLElement>('[data-recap-frame]')!;
    const root = frame.querySelector<HTMLElement>('.recap')!;
    const sections = [...frame.querySelectorAll('.credit')].map((section) => section.getAttribute('data-section'));
    const chatters = frame.querySelectorAll('[data-section="chatters"] .entry');

    expect(frame.getAttribute('data-nnz-theme')).toBe('ink');
    expect(frame.style.getPropertyValue('--nnz-accent')).toBe('#ff0066');
    expect(root.getAttribute('data-layout')).toBe('credits');
    expect(root.getAttribute('data-motion')).toBe('fit');
    expect(sections).toEqual(['chatters', 'subs', 'bits']);
    expect(chatters).toHaveLength(40);
    expect(frame.textContent).toContain('chatter40');
    expect(frame.textContent).not.toContain('reward1');
    expect(Number.parseFloat(root.style.getPropertyValue('--fit'))).toBeCloseTo((1080 - 128) / 3000, 3);
  });

  it('draws the grid layout when the channel chose it', async () => {
    widgets = [recapWidget({ layout: 'grid', overlayTheme: 'print' })];
    await openLong();

    const frame = document.body.querySelector<HTMLElement>('[data-recap-frame]')!;

    expect(frame.querySelector('.recap')?.getAttribute('data-layout')).toBe('grid');
    expect(frame.getAttribute('data-nnz-theme')).toBe('print');
  });

  it('falls back to the first theme and the theme accent for an unknown theme and a legacy accent', async () => {
    widgets = [recapWidget({ overlayTheme: 'nope', accentColor: '#9146ff' })];
    await openLong();

    const frame = document.body.querySelector<HTMLElement>('[data-recap-frame]')!;

    expect(frame.getAttribute('data-nnz-theme')).toBe('sticker');
    expect(frame.style.getPropertyValue('--nnz-accent')).toBe('');
  });

  it('with no recap overlay installed shows a details modal with every recap section and its values', async () => {
    widgets = [];
    await openLong();

    const details = document.body.querySelector('[data-recap-details]')!;
    const keys = [...details.querySelectorAll('[data-recap-section]')].map((section) => section.getAttribute('data-recap-section'));

    expect(document.body.querySelector('[data-recap-frame]')).toBeNull();
    expect(document.body.querySelector('[data-recap-save]')).toBeNull();
    expect(keys).toEqual(['stream', 'subs', 'followers', 'raids', 'chatters', 'songs', 'bits', 'redemptions', 'commands']);
    expect(details.querySelectorAll('[data-recap-section="chatters"] [data-recap-entry]')).toHaveLength(40);
    expect(details.querySelector('[data-recap-section="chatters"]')?.textContent).toContain('chatter40');
    expect(details.querySelector('[data-recap-section="redemptions"]')?.textContent).toContain('reward10');
    expect(details.querySelector('[data-recap-section="subs"]')?.textContent).toContain('gifter8');
    expect(details.querySelector('[data-recap-section="subs"]')?.textContent).toContain('selfsub2');
    expect(details.querySelector('[data-recap-section="stream"]')?.textContent).toContain('87');
    expect(details.querySelector('[data-recap-section="raids"]')?.textContent).toContain('None');
    expect(document.body.textContent).toContain('No recap overlay is installed');
  });
});
