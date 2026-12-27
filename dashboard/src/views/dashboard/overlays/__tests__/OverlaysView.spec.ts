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

import { i18n } from '@/i18n';

import type { Widget } from '@/api/widgets';

import OverlayRow from '../components/OverlayRow.vue';
import OverlaysView from '../OverlaysView.vue';
import en from '../i18n/en.json';
import scriptsEn from '../../scripts/i18n/en.json';

type Options = {
  params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
  body?: unknown;
};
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

const SECRET = 'SECRET123';

const calls: Call[] = [];
let widgets: Record<string, unknown>[] = [];
let required: Record<string, unknown>[] = [];
let listFails: boolean = false;

const gallery = [
  {
    id: 'g1',
    name: 'Chat Box',
    description: 'Shows chat on stream.',
    framework: 'vue',
    trustTier: 'first_party',
    installCount: 4,
    availableInSaaS: true,
  },
  {
    id: 'g2',
    name: 'Goal Bar',
    description: 'Fills up toward a goal.',
    framework: 'vue',
    trustTier: 'first_party',
    installCount: 2,
    availableInSaaS: true,
  },
];

const widget = (
  id: string,
  name: string,
  over: Record<string, unknown> = {},
) => ({
  id,
  name,
  description: `${name} description`,
  framework: 'vue',
  source: 'user',
  isEnabled: true,
  overlayUrl: `https://bot.example/overlay?widgetId=${id}&token=${SECRET}`,
  activeVersionId: null,
  galleryItemId: null,
  settings: {},
  eventSubscriptions: [],
  lastRuntimeError: null,
  lastRanAt: null,
  createdAt: '2026-01-01T10:00:00Z',
  updatedAt: '2026-01-01T10:00:00Z',
  galleryUpdateAvailable: false,
  isAttached: false,
  isCustomized: false,
  ...over,
}) as const satisfies Record<string, unknown>;

// The bot sends the newest edit first; the last runs are in another order, so each sort key shows its own order.
const fixtures = (): Record<string, unknown>[] => [
  widget('w1', 'Spotify NowPlaying', {
    source: 'first_party',
    isAttached: true,
    eventSubscriptions: ['spotify.track_changed', 'channel.subscription.gift', 'follow'],
    updatedAt: '2026-01-04T10:00:00Z',
  }),
  widget('w2', 'Feather Alert', {
    lastRuntimeError: 'TypeError: feather is undefined',
    lastRanAt: '2026-10-12T20:00:00Z',
    updatedAt: '2026-01-03T10:00:00Z',
  }),
  widget('w3', 'Audio', { isEnabled: false, updatedAt: '2026-01-02T10:00:00Z' }),
  widget('w4', 'Chat Box', {
    isEnabled: false,
    overlayUrl: null,
    isCustomized: true,
    lastRanAt: '2026-10-11T20:00:00Z',
  }),
];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string): Promise<Answer> => {
      calls.push({
        method: 'GET',
        path,
        body: undefined,
      });

      if (path.endsWith('/blast-radius')) {
        return {
          data: {
            data: {
              categories: [
                {
                  categoryKey: 'blast_radius_category_widget_versions',
                  count: 3,
                  sample: [],
                },
              ],
              isMinimum: false,
            },
          },
          response: { status: 200, ok: true },
        };
      }

      if (path.endsWith('/audio-mix'))
        return { data: { data: null }, response: { status: 200, ok: true } };

      if (listFails)
        return { error: { status: 'error' }, response: { status: 500, ok: false } };

      if (path.endsWith('/overlays/required'))
        return { data: { data: required }, response: { status: 200, ok: true } };

      if (path.endsWith('/widget-gallery')) {
        return {
          data: {
            data: gallery,
            hasMore: false,
            nextPage: null,
          },
          response: { status: 200, ok: true },
        };
      }

      return {
        data: {
          data: widgets,
          hasMore: false,
          nextPage: null,
        },
        response: { status: 200, ok: true },
      };
    },
    PUT: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'PUT',
        path,
        body: options?.body,
      });

      const id = String(options?.params?.path?.widgetId);
      const body = options?.body as Record<string, unknown>;

      widgets = widgets.map((row) =>
        row.id === id
          ? { ...row, ...body }
          : row);

      return { data: { data: null }, response: { status: 200, ok: true } };
    },
    DELETE: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'DELETE',
        path,
        body: options?.params?.path?.widgetId,
      });

      widgets = widgets.filter((row) => row.id !== options?.params?.path?.widgetId);

      return { data: undefined, response: { status: 204, ok: true } };
    },
    POST: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options?.body,
      });

      if (path.endsWith('/widgets/clone')) {
        const asked = options?.body as { installedWidgetId: string };
        const source = widgets.find((row) => row.id === asked.installedWidgetId);
        const copy = widget('w8', `${String(source?.name)} copy`, { framework: source?.framework });

        widgets = [...widgets, copy];

        return { data: { data: copy }, response: { status: 201, ok: true } };
      }

      // A new channel key: every overlay address changes at once.
      if (path.endsWith('/channels/{channelId}/overlay-token/rotate')) {
        widgets = widgets.map((row) =>
          row.overlayUrl
            ? { ...row, overlayUrl: String(row.overlayUrl).replace(SECRET, 'NEWKEY') }
            : row);

        return { data: { data: 'NEWKEY' }, response: { status: 200, ok: true } };
      }

      // A new address for one overlay: both addresses work until the grace time.
      if (path.endsWith('/widgets/{widgetId}/overlay-token/rotate')) {
        const id = String(options?.params?.path?.widgetId);
        const before = widgets.find((row) => row.id === id);
        const newUrl = `https://bot.example/overlay?widgetId=${id}&token=NEWWIDGET`;

        widgets = widgets.map((row) =>
          row.id === id
            ? { ...row, overlayUrl: newUrl }
            : row);

        return {
          data: {
            data: {
              widgetId: id,
              previousUrl: before?.overlayUrl,
              newUrl,
              graceExpiresAt: new Date(Date.now() + 10 * 60_000).toISOString(),
            },
          },
          response: { status: 200, ok: true },
        };
      }

      // The bot builds the system version as a new saved version: the code is no longer the owner's edit.
      if (path.endsWith('/update-from-gallery')) {
        const id = String(options?.params?.path?.widgetId);

        widgets = widgets.map((row) =>
          row.id === id
            ? {
                ...row,
                isCustomized: false,
                galleryUpdateAvailable: false,
              }
            : row);

        const updated = widgets.find((row) => row.id === id);

        return { data: { data: updated }, response: { status: 200, ok: true } };
      }

      if (path.endsWith('/widgets/install/{galleryItemId}')) {
        const item = gallery.find((row) => row.id === options?.params?.path?.galleryItemId);
        const installed = widget('w7', String(item?.name), {
          source: 'first_party',
          galleryItemId: item?.id,
        });

        widgets = [...widgets, installed];

        return { data: { data: installed }, response: { status: 201, ok: true } };
      }

      const body = options?.body as { name: string; framework: string };
      const made = widget('w9', body.name, { framework: body.framework });

      widgets = [...widgets, made];

      return { data: { data: made }, response: { status: 201, ok: true } };
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useObsRepairsWidgets', () => ({
  useObsRepairsWidgets: () => ref<boolean>(false),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;
let router: Router;
const written: string[] = [];

beforeEach(() => {
  // The list sort is kept in localStorage; each test starts with a new visitor's order.
  localStorage.clear();
  calls.length = 0;
  written.length = 0;
  listFails = false;
  widgets = fixtures();
  required = [];
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
  // The delete confirm words its blast list with the scripts page's shared lines.
  i18n.global.mergeLocaleMessage('en', scriptsEn);

  Object.defineProperty(navigator, 'clipboard', {
    configurable: true,
    value: {
      writeText: async (text: string): Promise<void> => {
        written.push(text);
      },
    },
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.restoreAllMocks();
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(url: string = '/app/overlays'): Promise<void> {
  const blank = { template: '<div />' };

  router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/overlays',
        name: 'dashboard-overlays',
        component: blank,
      },
    ],
  });

  await router.push(url);

  mounted = mount(OverlaysView, {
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

const text = (): string => document.body.textContent ?? '';
const dialogText = (): string => document.body.querySelector('[role="dialog"]')?.textContent ?? '';
const rowNames = (): string[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-overlay-row]')].map(
    (row) => row.querySelector('span.font-medium')?.textContent?.trim() ?? '',
  );
const tabCount = (label: string): string =>
  (
    [...document.body.querySelectorAll<HTMLElement>('[role="tab"]')].find((t) =>
      t.textContent?.trim().startsWith(label),
    )?.textContent ?? ''
  )
    .replace(label, '')
    .trim();
const detail = (): HTMLElement =>
  document.body.querySelector('[data-overlay-detail]') as HTMLElement;
const button = (label: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
    b.textContent?.includes(label),
  ) as HTMLButtonElement;

const moreMenu = (): HTMLElement =>
  document.body.querySelector('[data-overlays-more]') as HTMLElement;

const typeSearch = async (value: string): Promise<void> => {
  const input = document.body.querySelector('input[type="search"]') as HTMLInputElement;

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
};

const pressedRows = (): number =>
  document.body.querySelectorAll('[data-overlay-row] [aria-pressed="true"]').length;

function stubPhone(matches: boolean): void {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches,
    media: query,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
    addListener: () => undefined,
    removeListener: () => undefined,
  }));
}

describe('OverlaysView', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('highlights no row on a phone while no overlay is open, and the open one once it is', async () => {
    stubPhone(true);
    await open();

    expect(pressedRows()).toBe(0);

    await router.push('/app/overlays?id=w2');
    await settle();

    expect(pressedRows()).toBe(1);
  });

  it('starts with no overlay selected on a wide screen, like the other list pages', async () => {
    stubPhone(false);
    await open();

    expect(pressedRows()).toBe(0);
    expect(document.body.querySelector('[data-slot="list-detail-detail"]')).toBeNull();
  });

  it('counts each tab from the list and filters the list by it', async () => {
    await open();

    expect(tabCount('All')).toBe('4');
    expect(tabCount('On')).toBe('2');
    expect(tabCount('Off')).toBe('2');
    expect(tabCount('Failed')).toBe('1');
    expect(rowNames()).toEqual(['Spotify NowPlaying', 'Feather Alert', 'Audio', 'Chat Box']);

    await router.push('/app/overlays?view=on');
    await settle();
    expect(rowNames()).toEqual(['Spotify NowPlaying', 'Feather Alert']);

    await router.push('/app/overlays?view=off');
    await settle();
    expect(rowNames()).toEqual(['Audio', 'Chat Box']);

    await router.push('/app/overlays?view=failed');
    await settle();
    expect(rowNames()).toEqual(['Feather Alert']);
  });

  // Owner 2026-12-06: every list page sorts the same way ("where is my sorter?").
  it('sorts the list by last edit, by name and by last run, and flips the order', async () => {
    await open();

    const sort = document.body.querySelector<HTMLElement>('[data-list-sort]')!;
    const choose = (label: string): void =>
      [...sort.querySelectorAll<HTMLElement>('button')].find((button) => button.textContent?.trim() === label)!.click();

    expect(rowNames()).toEqual(['Spotify NowPlaying', 'Feather Alert', 'Audio', 'Chat Box']);

    choose('A to Z');
    await settle();
    expect(rowNames()).toEqual(['Audio', 'Chat Box', 'Feather Alert', 'Spotify NowPlaying']);

    sort.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
    await settle();
    expect(rowNames()).toEqual(['Spotify NowPlaying', 'Feather Alert', 'Chat Box', 'Audio']);

    choose('Last run');
    await settle();
    expect(rowNames()).toEqual(['Feather Alert', 'Chat Box', 'Spotify NowPlaying', 'Audio']);
  });

  it('lists the required overlays too, so their settings can be edited here', async () => {
    required = [{ key: 'audio', widget: widgets.find((row) => row.id === 'w3') }];
    await open();

    expect(rowNames()).toEqual(['Spotify NowPlaying', 'Feather Alert', 'Audio', 'Chat Box']);
    expect(tabCount('All')).toBe('4');
  });

  it('filters the list by the name typed in the search box', async () => {
    await open();
    await typeSearch('feath');

    expect(rowNames()).toEqual(['Feather Alert']);
  });

  it('says which overlays are on, off, attached or failing in the row', async () => {
    await open();

    const rows: HTMLElement[] = [
      ...document.body.querySelectorAll<HTMLElement>('[data-overlay-row]'),
    ];

    // Short, because the row of a phone cuts a longer text.
    expect(rows[0]!.textContent).toContain('Open in a source');
    expect(rows[1]!.textContent).toContain('Fails');
    expect(rows[2]!.textContent).toContain('Off');
    expect(rows[0]!.textContent).not.toContain('Fails');
  });

  it('puts a green, orange or red dot before the status text, and none is color only', async () => {
    await open();

    const rows: HTMLElement[] = [
      ...document.body.querySelectorAll<HTMLElement>('[data-overlay-row]'),
    ];
    const dotOf = (row: HTMLElement | undefined) => row?.querySelector('[data-overlay-dot]');

    expect(dotOf(rows[0])?.className).toContain('ok');
    expect(dotOf(rows[1])?.className).toContain('bad');
    expect(dotOf(rows[2])?.className).not.toMatch(/ok|bad|warn/);
    expect(rows[0]!.textContent).toContain('Open in a source');
  });

  it('shows an orange dot for an enabled overlay with nothing attached', () => {
    const wrapper = mount(OverlayRow, {
      props: { widget: widget('w9', 'Emote Wall') as unknown as Widget, selected: false },
      global: { plugins: [i18n] },
    });

    expect(wrapper.find('[data-overlay-dot]').classes()).toContain('warn');
    expect(wrapper.text()).toContain('Nothing attached');
  });

  it('leaves the stranded sentence to the Connect dialog, not the row, since the dot already warns there', async () => {
    const enabled = mount(OverlayRow, {
      props: { widget: widget('w10', 'Emote Wall') as unknown as Widget, selected: false },
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
      attachTo: document.body,
    });

    expect(enabled.find('[data-obs-setup-warning]').exists()).toBe(false);

    await enabled.find('[data-obs-setup-open]').trigger('click');
    await flushPromises();

    expect(document.body.textContent).toContain(en.dashboard.overlays.setup.notLoaded);
    enabled.unmount();

    const off = mount(OverlayRow, {
      props: {
        widget: widget('w11', 'Old Wall', { isEnabled: false }) as unknown as Widget,
        selected: false,
      },
      global: { plugins: [i18n] },
    });

    expect(off.find('[data-obs-setup-warning]').exists()).toBe(false);
  });

  it('shows the overlay named in the address, with its kind, origin, events and description', async () => {
    await open('/app/overlays?id=w1');

    const head = detail().textContent ?? '';

    expect(detail().querySelector('h2')?.textContent).toBe('Spotify NowPlaying');
    expect(head).toContain('Built in');
    expect(head).toContain('Now playing');
    expect(head).toContain('Spotify NowPlaying description');
    expect(head).toContain('track changed');
    expect(head).toContain('subscription gift');
    expect(head).toContain('Reacts to 3 events');
  });

  // Stoney 2026-10-20 "also super messy": no framework, no internal event key, no catch-all kind badge.
  it('shows no technical noise in the detail', async () => {
    await open('/app/overlays?id=w2');

    const head = detail().textContent ?? '';

    expect(head).not.toContain('vue');
    expect(head).not.toContain(en.dashboard.overlays.kinds.overlay);
    expect(head).not.toContain('Framework');

    mounted?.unmount();
    await open('/app/overlays?id=w1');
    expect(detail().textContent).not.toContain('spotify.track_changed');
  });

  it('keeps the audio levels out of the list and opens them from the header', async () => {
    await open('/app/overlays');

    expect(document.body.querySelector('[data-view="audio-mix"]')).toBeNull();

    button(en.dashboard.overlays.audioMix.open).click();
    await settle();

    const panel = document.body.querySelector('[data-view="audio-mix"]') as HTMLElement;

    expect(panel).not.toBeNull();
    expect(panel.closest('[data-slot="side-panel"]')).not.toBeNull();
  });

  // Stoney 2026-12-22, on the 390 wide header: "do i really need to call the button stack out?"
  it('opens the audio levels from the More menu of a narrow header', async () => {
    await open('/app/overlays');
    moreMenu().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await settle();
    document.body.querySelector<HTMLElement>('[data-more-audio]')?.click();
    await settle();

    expect(document.body.querySelector('[data-view="audio-mix"]')).not.toBeNull();
  });

  it('asks before a new overlay key from the More menu of a narrow header', async () => {
    await open('/app/overlays');
    moreMenu().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await settle();
    document.body.querySelector<HTMLElement>('[data-more-overlay-key]')?.click();
    await settle();

    expect(document.body.textContent).toContain(en.dashboard.overlays.overlayKey.title);
  });

  // A key that is already plain ("follow") shows once, not as a name with the same word under it.
  it('names an event once when its key is already a plain word', async () => {
    await open('/app/overlays?id=w1');

    // The row's text block only (title and detail); the Test button beside it is not part of the name.
    const rows: string[] = [...detail().querySelectorAll('[data-event]')].map((row) =>
      (row.querySelector('[data-slot="summary-row-text"]')?.textContent ?? '')
        .replace(/\s+/g, ' ')
        .trim(),
    );

    expect(rows).toContain('follow');
    expect(rows).toContain('track changed');
  });

  it('opens the overlay of a row when it is picked', async () => {
    await open();

    (
      document.body.querySelectorAll<HTMLElement>(
        '[data-overlay-row] [data-slot="summary-row-body"]',
      )[2] as HTMLElement
    ).click();

    await settle();

    expect(router.currentRoute.value.query.id).toBe('w3');
    expect(detail().querySelector('h2')?.textContent).toBe('Audio');
  });

  it('switches an overlay off with a PUT of isEnabled only and moves it from the On tab to the Off tab', async () => {
    await open('/app/overlays?id=w1&view=on');
    const toggle = detail().querySelector('button[role="switch"]') as HTMLButtonElement;

    expect(toggle.getAttribute('aria-checked')).toBe('true');

    toggle.click();
    await settle();

    const puts = calls.filter((call) => call.method === 'PUT');

    expect(puts).toHaveLength(1);
    expect(puts[0]!.path).toContain('/widgets/{widgetId}');
    expect(puts[0]!.body).toEqual({ isEnabled: false });
    expect(tabCount('On')).toBe('1');
    expect(tabCount('Off')).toBe('3');
    expect(rowNames()).toEqual(['Feather Alert']);
  });

  it('copies the overlay address to the clipboard and never prints the token', async () => {
    await open('/app/overlays?id=w1');
    expect(text()).not.toContain(SECRET);

    button('Copy browser source address').click();
    await settle();

    expect(written).toEqual([`https://bot.example/overlay?widgetId=w1&token=${SECRET}`]);
    expect(text()).toContain('Address copied');
    expect(text()).not.toContain(SECRET);
  });

  it('says no overlay has the id in ?id= when it is unknown, with a Back link to the list', async () => {
    await open('/app/overlays?id=ghost');

    expect(text()).toContain('No overlay has the id "ghost".');
    expect(document.body.querySelector('[data-overlay-detail]')).toBeNull();

    document.body.querySelector<HTMLElement>('[data-detail-back]')!.click();
    await settle();

    expect(router.currentRoute.value.query.id).toBeUndefined();
  });

  it('disables the copy button with a reason when the overlay has no address', async () => {
    await open('/app/overlays?id=w4');

    const copy = button('Copy browser source address');

    expect(copy.disabled).toBe(true);
    expect(detail().textContent).toContain('This overlay has no address yet.');
    expect(detail().textContent).toContain('Edited');
  });

  it('shows the failure text in Health and a Fails badge on the row', async () => {
    await open('/app/overlays?id=w2');

    const health = detail().querySelector('[data-slot="overlay-health"]') as HTMLElement;

    expect(health.textContent).toContain('TypeError: feather is undefined');
    expect(health.textContent).toContain('Failed');
    expect(rowNames()).toContain('Feather Alert');
    expect(document.body.querySelectorAll('[data-overlay-row]')[1]!.textContent).toContain('Fails');
  });

  it('says a working overlay works, and a switched-off one is switched off', async () => {
    await open('/app/overlays?id=w1');
    expect(detail().querySelector('[data-slot="overlay-health"]')!.textContent).toContain('Works');

    expect(detail().querySelector('[data-slot="overlay-health"]')!.textContent).toContain(
      'A browser source is open',
    );

    await router.push('/app/overlays?id=w3');
    await settle();

    expect(detail().querySelector('[data-slot="overlay-health"]')!.textContent).toContain(
      'Switched off',
    );
  });

  it('creates an overlay from the header button, lists it and opens it', async () => {
    await open();

    button('New overlay').click();
    await settle();

    const name = document.body.querySelector('#new-overlay-name') as HTMLInputElement;

    button('Create overlay').click();
    await settle();

    expect(text()).toContain('Give the overlay a name.');
    expect(calls.some((call) => call.method === 'POST')).toBe(false);

    name.value = 'Goal bar';
    name.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
    button('Create overlay').click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);

    expect(posts[0]).toMatchObject({
      path: '/api/v{version}/channels/{channelId}/widgets',
      body: { name: 'Goal bar', framework: 'vue' },
    });

    expect(rowNames()).toContain('Goal bar');
    expect(router.currentRoute.value.query.id).toBe('w9');
  });

  it('installs a ready-made overlay picked from the gallery, lists it and opens it', async () => {
    await open();

    button('New overlay').click();
    await settle();

    // The first step stays short: the catalog is one step further, never a long list up front.
    expect(dialogText()).not.toContain('Chat Box');

    button('Choose from the catalog').click();
    await settle();

    expect(dialogText()).toContain('Chat Box');
    expect(dialogText()).toContain('Fills up toward a goal.');

    const search = document.body.querySelector('[role="dialog"] input[type="search"]') as HTMLInputElement;

    search.value = 'goal';
    search.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();

    expect(dialogText()).not.toContain('Chat Box');
    expect(dialogText()).toContain('Goal Bar');

    button('Back').click();
    await settle();

    expect(document.body.querySelector('#new-overlay-name')).not.toBeNull();

    button('Choose from the catalog').click();
    await settle();

    const pick = document.body.querySelector('#new-overlay-gallery-g2') as HTMLElement;

    pick.click();
    await settle();

    expect(document.body.querySelector('#new-overlay-name')).toBeNull();

    button('Add overlay').click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);
    expect(posts[0]!.path).toBe('/api/v{version}/channels/{channelId}/widgets/install/{galleryItemId}');
    expect(rowNames()).toContain('Goal Bar');
    expect(router.currentRoute.value.query.id).toBe('w7');
  });

  it('takes the system update of an edited built-in overlay only after the confirm, then drops the Edited badge', async () => {
    widgets = widgets.map((row) =>
      row.id === 'w4'
        ? {
            ...row,
            source: 'first_party',
            galleryItemId: 'g1',
            galleryUpdateAvailable: true,
          }
        : row);

    await open('/app/overlays?id=w4');

    expect(detail().textContent).toContain('A newer system version exists.');

    button('Update to system version').click();
    await settle();

    const confirm = (): string => document.body.querySelector('[role="alertdialog"]')?.textContent ?? '';

    expect(confirm()).toContain('Update Chat Box to the system version?');
    expect(confirm()).toContain('Your settings stay.');
    expect(calls.some((call) => call.path.endsWith('/update-from-gallery'))).toBe(false);

    button('Update overlay').click();
    await settle();

    const updates = calls.filter((call) => call.path.endsWith('/update-from-gallery'));

    expect(updates).toHaveLength(1);
    expect(updates[0]?.method).toBe('POST');
    expect(detail().textContent).not.toContain('Edited');
    expect(detail().textContent).not.toContain('A newer system version exists.');
    expect(document.body.querySelector('[role="alertdialog"]')).toBeNull();
  });

  it('offers no system update when the overlay already runs the system version', async () => {
    await open('/app/overlays?id=w1');

    expect(detail().textContent).not.toContain('A newer system version exists.');
    expect([...document.body.querySelectorAll('button')].some((b) => b.textContent?.includes('Update to system version'))).toBe(false);
  });

  it('duplicates the open overlay with its code and opens the copy', async () => {
    await open('/app/overlays?id=w2');

    button('Duplicate').click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);

    expect(posts[0]).toMatchObject({
      path: '/api/v{version}/channels/{channelId}/widgets/clone',
      body: { installedWidgetId: 'w2' },
    });

    expect(rowNames()).toContain('Feather Alert copy');
    expect(router.currentRoute.value.query.id).toBe('w8');
  });

  it('makes a new overlay key for the channel only after the confirm, then copies the address with the new key', async () => {
    await open('/app/overlays?id=w2');

    button('New overlay key').click();
    await settle();

    const confirm = (): string => document.body.querySelector('[role="alertdialog"]')?.textContent ?? '';

    expect(confirm()).toContain('Make a new overlay key?');
    expect(confirm()).toContain('Every overlay address and the voice listener link stop working');
    expect(calls.some((call) => call.path.endsWith('/overlay-token/rotate'))).toBe(false);

    button('Make new key').click();
    await settle();

    const rotations = calls.filter((call) => call.path.endsWith('/overlay-token/rotate'));

    expect(rotations).toHaveLength(1);
    expect(rotations[0]?.path).toBe('/api/v{version}/channels/{channelId}/overlay-token/rotate');
    expect(document.body.querySelector('[role="alertdialog"]')).toBeNull();

    expect(text()).toContain(
      'New overlay key made. Copy each overlay address into OBS again, and copy the voice listener link again.',
    );

    expect(text()).not.toContain('NEWKEY');

    button('Copy browser source address').click();
    await settle();

    expect(written.at(-1)).toBe('https://bot.example/overlay?widgetId=w2&token=NEWKEY');
  });

  it('makes a new address for one overlay after the confirm and says until when the old one works', async () => {
    await open('/app/overlays?id=w2');

    button('New address').click();
    await settle();

    const confirm = (): string => document.body.querySelector('[role="alertdialog"]')?.textContent ?? '';

    expect(confirm()).toContain('Make a new address for Feather Alert?');
    expect(confirm()).toContain('Both addresses work for a short while');
    expect(calls.some((call) => call.path.endsWith('/overlay-token/rotate'))).toBe(false);

    button('Make new address').click();
    await settle();

    const rotations = calls.filter((call) => call.path.endsWith('/overlay-token/rotate'));

    expect(rotations).toHaveLength(1);
    expect(rotations[0]?.path).toBe('/api/v{version}/channels/{channelId}/widgets/{widgetId}/overlay-token/rotate');
    expect(detail().textContent).toContain('New address made. The old one stops working in 10 minutes.');
    expect(detail().textContent).not.toContain('NEWWIDGET');

    button('Copy browser source address').click();
    await settle();

    expect(written.at(-1)).toBe('https://bot.example/overlay?widgetId=w2&token=NEWWIDGET');
  });

  it('deletes an overlay only after the confirm lists what goes with it, then closes its detail', async () => {
    await open('/app/overlays?id=w2');

    button('Delete').click();
    await settle();

    expect(text()).toContain('Delete Feather Alert?');
    expect(text()).toContain('3 saved versions of this overlay');
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);

    button('Delete overlay').click();
    await settle();

    const deletes = calls.filter((call) => call.method === 'DELETE');

    expect(deletes).toHaveLength(1);
    expect(deletes[0]).toMatchObject({ body: 'w2' });
    expect(rowNames()).not.toContain('Feather Alert');
    expect(router.currentRoute.value.query.id).toBeUndefined();
  });

  it('says so when the bot has no overlays', async () => {
    widgets = [];
    await open();

    expect(rowNames()).toEqual([]);
    expect(text()).toContain('This channel has no overlays yet.');
  });

  it('shows an error with a retry when the list cannot load', async () => {
    listFails = true;
    await open();

    expect(text()).toContain('The overlays could not load.');
    listFails = false;
    button('Try again').click();
    await settle();

    expect(rowNames()).toHaveLength(4);
  });
});
