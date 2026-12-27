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
import { createMemoryHistory, createRouter, createWebHistory, type Router, type RouterHistory } from 'vue-router';

import { position, pressBack } from '@/__tests__/backHistory';
import { timersKey } from '@/api/liveOps';
import { chooseTarget, openTargetPicker } from '@/components/layout/__tests__/targetPickerDom';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import TimersView from '../TimersView.vue';

type Options = {
  params?: { path?: Record<string, unknown> };
  body?: Record<string, unknown>;
};
type Call = {
  method: string;
  path: string;
  id: unknown;
  body: Record<string, unknown> | undefined;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};
type Row = Record<string, unknown>;

const calls: Call[] = [];
let rows: Row[] = [];
let refusePut: string | null = null;
let templateChanges: Row[] = [];
let held: string[] = ['timers:read', 'timers:write', 'chattriggers:read', 'chattriggers:write'];

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });

const timer = (id: string, overrides: Row = {}) =>
  ({
    id,
    name: `Timer ${id}`,
    messages: ['Follow the channel'],
    messageCount: 1,
    intervalMinutes: 15,
    minChatActivity: 3,
    isEnabled: true,
    fireOnce: false,
    speakWithTts: false,
    pipelineId: null,
    lastFiredAt: null,
    nextMessageIndex: 0,
    createdAt: '2026-10-01T10:00:00Z',
    updatedAt: '2026-10-01T10:00:00Z',
    ...overrides,
  }) as const satisfies Row;

function read(path: string, options?: Options): Answer {
  const id = options?.params?.path?.id;

  if (path.endsWith('/roles/effective/me'))
    return ok({ heldActionKeys: held });

  if (path.endsWith('/platform-default'))
    return ok({ changes: templateChanges });

  if (typeof id === 'string')
    return ok(rows.find((row) => row.id === id));

  if (path.endsWith('/stream/categories'))
    return ok([{ id: '32502', name: 'World of Warships' }]);

  if (path.endsWith('/commands'))
    return ok([{ id: 'c1', name: 'hello' }]);

  if (path.endsWith('/timers'))
    return ok(rows.map((row) => ({ ...row, messageCount: (row.messages as string[]).length })));

  return ok(null);
}

function write(method: string, path: string, options?: Options): Answer {
  const id = options?.params?.path?.id;

  calls.push({
    method,
    path,
    id,
    body: options?.body,
  });

  if (method === 'PUT' && refusePut)
    return { error: { message: refusePut }, response: { status: 400, ok: false } };

  if (method === 'PUT') {
    rows = rows.map((row) =>
      row.id === id
        ? { ...row, ...options?.body }
        : row);
  }

  if (method === 'DELETE') {
    rows = rows.filter((row) => row.id !== id);
  }

  if (method === 'POST' && path.endsWith('/toggle')) {
    rows = rows.map((row) =>
      row.id === id
        ? { ...row, isEnabled: !row.isEnabled }
        : row);
  }

  if (method === 'POST' && path.endsWith('/timers')) {
    rows.push(timer('new', options?.body));

    return { data: { data: { id: 'new' } }, response: { status: 201, ok: true } };
  }

  return { response: { status: 200, ok: true } };
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => read(path, options),
    POST: async (path: string, options?: Options) => write('POST', path, options),
    PUT: async (path: string, options?: Options) => write('PUT', path, options),
    DELETE: async (path: string, options?: Options) => write('DELETE', path, options),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let router: Router;
let pinia: Pinia;
let queries: QueryClient;

beforeEach(() => {
  localStorage.clear();
  calls.length = 0;

  rows = [
    timer('t1', { name: 'Follow reminder' }),
    timer('t2', {
      name: 'Discord invite',
      isEnabled: false,
      messages: ['Join us', 'Link in bio'],
    }),
  ];

  refusePut = null;
  templateChanges = [];
  held = ['timers:read', 'timers:write', 'chattriggers:read', 'chattriggers:write'];
  pinia = createPinia();
  setActivePinia(pinia);
  queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
}

async function open(
  url: string = '/app/triggers-timers',
  history: RouterHistory = createMemoryHistory(),
  before?: string,
): Promise<void> {
  router = createRouter({
    history,
    routes: [
      {
        path: '/app/triggers-timers',
        name: 'dashboard-triggers-timers',
        component: { template: '<div />' },
      },
      { path: '/home', component: { template: '<div />' } },
    ],
  });

  if (before) {
    await router.push(before);
  }

  await router.push(url);

  mounted = mount(TimersView, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const rowNames = (): (string | undefined)[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-timer-row]')].map(
    (row) => row.dataset.timerName,
  );
const rowOf = (name: string): HTMLElement =>
  document.body.querySelector(`[data-timer-name="${name}"]`) as HTMLElement;
const editor = (): HTMLElement | null => document.body.querySelector('[data-timer-editor]');

// A page tab by its label; the row count beside the label is read apart, from [data-tab-count].
const tabLabel = (tab: Element): string => {
  const copy = tab.cloneNode(true) as Element;

  copy.querySelector('[data-tab-count]')?.remove();

  return copy.textContent?.trim() ?? '';
};

const tab = (label: string): HTMLButtonElement | undefined =>
  [...document.body.querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((node) => tabLabel(node) === label);
const buttonByText = (label: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  ) as HTMLButtonElement;
const field = (label: string): HTMLInputElement =>
  document.body.querySelector(`[aria-label="${label}"]`) as HTMLInputElement;
const switchOf = (title: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLElement>('[data-slot="setting-row"], label')]
    .find((row) => row.textContent?.includes(title))
    ?.querySelector('button[role="switch"]') as HTMLButtonElement;
const writes = (method: string): Call[] => calls.filter((call) => call.method === method);

async function type(el: HTMLInputElement | HTMLTextAreaElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

// Types into the category search, waits out its debounce and picks the one result Twitch answers.
async function pickCategory(search: string): Promise<void> {
  const box = document.body.querySelector<HTMLInputElement>('[data-field="category-search"]')!;

  await type(box, search);
  await new Promise((done) => setTimeout(done, 350));
  await settle();
  await click(document.body.querySelector<HTMLElement>('[data-category-result]')!);
}

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

describe('Triggers and timers page', () => {
  it('lists every timer of the channel, A to Z', async () => {
    await open();

    expect(rowNames()).toEqual(['Discord invite', 'Follow reminder']);
  });

  // Owner 2026-12-06: every list page sorts the same way ("dude.... CONSISTENCY!!!!!!").
  it('sorts the timers by name, last run or newest, and flips the order', async () => {
    rows = [
      timer('t1', { name: 'Follow reminder', lastFiredAt: '2026-10-05T10:00:00Z' }),
      timer('t2', { name: 'Discord invite', createdAt: '2026-10-02T10:00:00Z' }),
    ];

    await open();

    const sort = document.body.querySelector<HTMLElement>('[data-list-sort]')!;

    const choose = async (label: string): Promise<void> => {
      [...sort.querySelectorAll<HTMLElement>('button')].find((button) => button.textContent?.trim() === label)!.click();
      await flushPromises();
    };

    sort.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
    await flushPromises();
    expect(rowNames()).toEqual(['Follow reminder', 'Discord invite']);

    await choose('Last run');
    expect(rowNames()).toEqual(['Follow reminder', 'Discord invite']);

    await choose('Newest');
    expect(rowNames()).toEqual(['Discord invite', 'Follow reminder']);
  });

  it('opens the timer in the editor with its saved values', async () => {
    await open();
    await click(rowOf('Discord invite'));

    expect(editor()).not.toBeNull();
    expect(field('Name').value).toBe('Discord invite');
    expect(field('Minutes between posts').value).toBe('15');
    expect(field('Messages').value).toBe('Join us\nLink in bio');
  });

  it('shows an example line as the placeholder of an empty Messages field, in the editor and the dialog', async () => {
    await open();
    await click(rowOf('Discord invite'));

    expect(field('Messages').placeholder).toBe('Time to hydrate and stretch, chat!');

    await click(buttonByText('New timer'));

    expect(field('Messages').placeholder).toBe('Time to hydrate and stretch, chat!');
  });

  it('names the default of the interval and of the chat lines in the field hints', async () => {
    await open();
    await click(rowOf('Discord invite'));

    const hints = [...document.body.querySelectorAll<HTMLElement>('[data-slot="field-info"] .sr-only')]
      .map((hint) => hint.textContent ?? '');

    expect(hints.some((hint) => hint.includes('Default 30'))).toBe(true);
    expect(hints.some((hint) => hint.includes('Default 0'))).toBe(true);
  });

  it('saves only the changed fields, and a messages list one message per line', async () => {
    await open();
    await click(rowOf('Follow reminder'));
    await type(field('Minutes between posts'), '30');
    await type(field('Messages'), 'One\nTwo');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')).toHaveLength(1);
    expect(writes('PUT')[0]!.id).toBe('t1');
    expect(writes('PUT')[0]!.body).toEqual({ intervalMinutes: 30, messages: ['One', 'Two'] });
  });

  it('shows the command a timer is bound to when it opens in the editor', async () => {
    rows = [timer('t1', { name: 'Follow reminder', target: { kind: 0, id: 'c1' } })];

    await open();
    await click(rowOf('Follow reminder'));

    expect(editor()!.querySelector('[data-target-picker]')!.textContent).toContain('!hello');
  });

  it('sends a command target when a command is chosen for the timer', async () => {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;
    Element.prototype.scrollIntoView = (): void => undefined;

    await open();
    await click(rowOf('Follow reminder'));

    await click(buttonByText('Actions'));
    await openTargetPicker(editor()!);
    await chooseTarget('!hello');
    await settle();
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ messages: [], target: { kind: 0, id: 'c1' } });
  });

  it('keeps the draft and shows the reason when the bot refuses the save', async () => {
    refusePut = 'Interval too short';
    await open();
    await click(rowOf('Follow reminder'));
    await type(field('Minutes between posts'), '1');
    await click(buttonByText('Save changes'));

    expect(editor()!.querySelector('[role="alert"]')?.textContent).toContain('Interval too short');
    expect(field('Minutes between posts').value).toBe('1');
  });

  it('turns a timer on from the editor switch and the list shows it', async () => {
    await open();
    await click(rowOf('Discord invite'));
    await click(switchOf('Enabled'));

    expect(writes('POST').map((call) => [call.path.endsWith('/toggle'), call.id])).toEqual([
      [true, 't2'],
    ]);

    expect(rowOf('Discord invite').textContent).not.toContain('Off');
  });

  it('turns a timer on from its row, without opening it', async () => {
    await open();
    await click(field('Discord invite'));

    expect(writes('POST').map((call) => [call.path.endsWith('/toggle'), call.id])).toEqual([
      [true, 't2'],
    ]);

    expect(rowOf('Discord invite').textContent).not.toContain('Off');
    expect(editor()).toBeNull();
  });

  it('duplicates a timer as a switched-off copy with the same lines and rhythm, and opens the copy', async () => {
    await open();
    await click(rowOf('Discord invite'));
    await click(buttonByText('Duplicate'));

    expect(writes('POST')).toHaveLength(1);

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Discord invite copy',
      messages: ['Join us', 'Link in bio'],
      intervalMinutes: 15,
      isEnabled: false,
    });

    expect(rowNames()).toContain('Discord invite copy');
    expect(field('Name').value).toBe('Discord invite copy');
  });

  // A restore overwrites what the streamer typed, so it asks first.
  it('restores the default of a template timer only after the confirm', async () => {
    templateChanges = [{
      field: 'interval',
      current: '15',
      default: '30',
    }];

    await open();
    await click(rowOf('Follow reminder'));
    await click(buttonByText('Restore default'));

    expect(writes('POST')).toHaveLength(0);

    await click(document.body.querySelector<HTMLElement>('[data-confirm-action]')!);

    expect(
      writes('POST').map((call) => [call.path.endsWith('/platform-default/restore'), call.id]),
    ).toEqual([[true, 't1']]);
  });

  it('limits a timer to a picked category, saves the list, and removes it again', async () => {
    await open();
    await click(rowOf('Follow reminder'));

    expect(editor()!.querySelector('[data-timer-category]')).toBeNull();
    expect(editor()!.textContent).toContain('Every category');

    await pickCategory('Warships');

    expect(editor()!.querySelector('[data-timer-category]')!.textContent).toContain('World of Warships');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')).toHaveLength(1);

    expect(writes('PUT')[0]!.body).toEqual({
      categories: [{
        platform: 'twitch',
        categoryId: '32502',
        name: 'World of Warships',
      }],
    });

    await click(document.body.querySelector<HTMLElement>('[aria-label="Remove World of Warships"]')!);
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[1]!.body).toEqual({ categories: [] });
  });

  it('saves a timer without categories exactly as before', async () => {
    await open();
    await click(rowOf('Follow reminder'));
    await type(field('Minutes between posts'), '20');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ intervalMinutes: 20 });
  });

  it('keeps the categories in a duplicate', async () => {
    const kept = {
      platform: 'twitch',
      categoryId: '32502',
      name: 'World of Warships',
    };

    rows = [timer('t1', { name: 'Follow reminder', categories: [kept] })];

    await open();
    await click(rowOf('Follow reminder'));
    await click(buttonByText('Duplicate'));

    expect(writes('POST')[0]!.body).toMatchObject({ categories: [kept] });
  });

  it('creates a timer limited to a category from the dialog', async () => {
    await open();
    await click(buttonByText('New timer'));
    await type(field('Name'), 'Hydrate');
    await type(field('Messages'), 'Drink water');
    await pickCategory('Warships');
    await click(buttonByText('Create timer'));

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Hydrate',
      categories: [{
        platform: 'twitch',
        categoryId: '32502',
        name: 'World of Warships',
      }],
    });
  });

  it('creates a timer from the dialog and selects it', async () => {
    await open();
    await click(buttonByText('New timer'));
    await type(field('Name'), 'Hydrate');
    await type(field('Messages'), 'Drink water\nStretch');
    await click(buttonByText('Create timer'));

    expect(writes('POST')).toHaveLength(1);

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Hydrate',
      messages: ['Drink water', 'Stretch'],
      intervalMinutes: 30,
    });

    expect(rowNames()).toContain('Hydrate');
  });

  it('sends the command chosen in the create dialog as the new timer target', async () => {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;
    Element.prototype.scrollIntoView = (): void => undefined;

    await open();
    await click(buttonByText('New timer'));
    await type(field('Name'), 'Hydrate');
    await click(buttonByText('Actions'));

    await openTargetPicker();
    await chooseTarget('!hello');
    await settle();
    await click(buttonByText('Create timer'));

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Hydrate',
      messages: [],
      target: { kind: 0, id: 'c1' },
    });
  });

  it('refuses an interval outside 1 to 1440 before sending and says why', async () => {
    await open();
    await click(rowOf('Follow reminder'));
    await type(field('Minutes between posts'), '0');

    expect(editor()!.querySelector('[data-timer-problem]')?.textContent).toContain('1 to 1440');
    expect(buttonByText('Save changes').disabled).toBe(true);

    await click(buttonByText('Save changes'));

    expect(writes('PUT')).toHaveLength(0);
  });

  it('deletes a timer only after the confirm and drops it from the list', async () => {
    await open();
    await click(rowOf('Follow reminder'));
    await click(buttonByText('Delete'));

    expect(writes('DELETE')).toHaveLength(0);

    await click(buttonByText('Delete timer'));

    expect(writes('DELETE').map((call) => call.id)).toEqual(['t1']);
    expect(rowNames()).toEqual(['Discord invite']);
  });

  it('shows a timer another dashboard added once the live signal marks the list stale', async () => {
    await open();

    rows.push(timer('t3', { name: 'Raid call' }));
    await queries.invalidateQueries({ queryKey: timersKey('c1') });
    await settle();

    expect(rowNames()).toContain('Raid call');
  });
});

describe('Timer reply delivery', () => {
  const chosen = (): string | undefined =>
    editor()!.querySelector('[data-reply-delivery] [data-state="on"]')?.textContent?.trim();

  it('shows the reply delivery field next to the messages of a timer', async () => {
    await open();
    await click(rowOf('Follow reminder'));

    expect(editor()!.querySelector('[data-reply-delivery]')).not.toBeNull();
    expect(editor()!.textContent).toContain('Send the reply to');
  });

  it('shows Twitch chat for a timer that has no stored delivery, and saves nothing for it', async () => {
    await open();
    await click(rowOf('Follow reminder'));

    expect(chosen()).toBe('Twitch chat');
    expect(buttonByText('Save changes').disabled).toBe(true);
    expect(writes('PUT')).toHaveLength(0);
  });

  it('shows the stored target of a timer when it opens', async () => {
    rows = [timer('t1', { name: 'Follow reminder', replyDelivery: { target: 'both', html: false } })];

    await open();
    await click(rowOf('Follow reminder'));

    expect(chosen()).toBe('Both');
  });

  it('sends the new delivery when the target changes, and no other field', async () => {
    await open();
    await click(rowOf('Follow reminder'));

    await click(
      [...editor()!.querySelectorAll<HTMLButtonElement>('[data-reply-delivery] button')].find(
        (b) => b.textContent?.trim() === 'Chat overlay',
      )!,
    );

    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ replyDelivery: { target: 'overlay', html: false } });
  });

  it('keeps the stored delivery when another field changes', async () => {
    rows = [timer('t1', { name: 'Follow reminder', replyDelivery: { target: 'overlay', html: true } })];

    await open();
    await click(rowOf('Follow reminder'));
    await type(field('Minutes between posts'), '30');
    await click(buttonByText('Save changes'));

    expect(writes('PUT')[0]!.body).toEqual({ intervalMinutes: 30 });
  });

  const dialog = (): HTMLElement => document.body.querySelector('[role="dialog"]') as HTMLElement;
  const dialogTarget = (label: string): HTMLButtonElement =>
    [...dialog().querySelectorAll<HTMLButtonElement>('[data-reply-delivery] button')].find(
      (b) => b.textContent?.trim() === label,
    ) as HTMLButtonElement;

  it('shows the reply delivery field in the new timer dialog and sends chat when untouched', async () => {
    await open();
    await click(buttonByText('New timer'));

    expect(dialog().querySelector('[data-reply-delivery]')).not.toBeNull();

    await type(field('Name'), 'Hydrate');
    await type(field('Messages'), 'Drink water');
    await click(buttonByText('Create timer'));

    expect(writes('POST')[0]!.body).toMatchObject({
      name: 'Hydrate',
      replyDelivery: { target: 'chat', html: false },
    });
  });

  it('sends the chosen delivery from the new timer dialog', async () => {
    await open();
    await click(buttonByText('New timer'));
    await type(field('Name'), 'Hydrate');
    await type(field('Messages'), 'Drink water');
    await click(dialogTarget('Both'));
    await click(buttonByText('Create timer'));

    expect(writes('POST')[0]!.body).toMatchObject({ replyDelivery: { target: 'both', html: false } });
  });

  it('carries the delivery into a duplicate', async () => {
    rows = [timer('t1', { name: 'Follow reminder', replyDelivery: { target: 'both', html: false } })];

    await open();
    await click(rowOf('Follow reminder'));
    await click(buttonByText('Duplicate'));

    expect(writes('POST')[0]!.body).toMatchObject({ replyDelivery: { target: 'both', html: false } });
  });
});

describe('Triggers and timers permission gating', () => {
  it('shows a timers reader the list, a New timer that is in place but off, no editor, no Chat triggers tab', async () => {
    held = ['timers:read'];
    await open('/app/triggers-timers?timer=t1');

    expect(rowNames()).toContain('Follow reminder');
    expect(buttonByText('New timer').disabled).toBe(true);
    expect(editor()).toBeNull();
    expect(tab('Timers')).toBeDefined();
    expect(tab('Chat triggers')).toBeUndefined();
  });

  it('shows a person with timers:write and chattriggers:read the editor, New timer and both tabs', async () => {
    await open('/app/triggers-timers?timer=t1');

    expect(buttonByText('New timer')).toBeDefined();
    expect(editor()).not.toBeNull();
    expect(tab('Chat triggers')).toBeDefined();
  });

  it('hides the Timers tab from a person who holds only chattriggers:read', async () => {
    held = ['chattriggers:read'];
    await open('/app/triggers-timers');

    expect(tab('Timers')).toBeUndefined();
    expect(tab('Chat triggers')).toBeDefined();
  });

  it('hides the first-timer button in the empty list from a reader', async () => {
    held = ['timers:read'];
    rows = [];
    await open();

    expect(buttonByText('Make the first timer')).toBeUndefined();
  });
});

// Stoney 2026-11-03: "a close is a history pop". The real router on the real history.
describe('Triggers and timers page history', () => {
  const page = '/app/triggers-timers';
  const backLink = (): HTMLElement =>
    document.body.querySelector<HTMLElement>('[data-detail-back]')!;

  beforeEach(() => {
    window.history.replaceState(null, '', '/');
  });

  it('opens a timer with one step and closes it by popping, then Back leaves the page', async () => {
    await open(page, createWebHistory(), '/home');
    const start = position();

    await click(rowOf('Discord invite'));
    expect(position()).toBe(start + 1);
    expect(router.currentRoute.value.query.timer).toBe('t2');
    expect(editor()).not.toBeNull();

    await click(backLink());
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);
    expect(editor()).toBeNull();

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });

  it('closes a pasted link by replacing, so Back leaves the page', async () => {
    await open(`${page}?timer=t2`, createWebHistory(), '/home');
    const start = position();

    await click(backLink());
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });
});
