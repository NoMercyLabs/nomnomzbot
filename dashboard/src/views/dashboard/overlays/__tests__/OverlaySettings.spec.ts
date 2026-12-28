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

import OverlaysView from '../OverlaysView.vue';
import en from '../i18n/en.json';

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
type Field = Record<string, unknown>;

const calls: Call[] = [];
let widgets: Record<string, unknown>[] = [];
let schemas: Record<string, Field[]> = {};
let putRefusal: string | null = null;
let testRefusal: string | null = null;
let testAnswer = { delivered: true, attached: true };
let schemaless: string[] = [];

const text = (value: string): { key: string; text: string } => ({ key: `t.${value}`, text: value });

const fields = (): Field[] => [
  {
    key: 'showArt',
    label: text('Show album art'),
    type: 'bool',
    group: text('Appearance'),
    default: true,
    help: text('The cover beside the song'),
  },
  {
    key: 'size',
    label: text('Font size'),
    type: 'number',
    group: text('Appearance'),
    default: 24,
    min: 10,
    max: 72,
    step: 2,
  },
  {
    key: 'accent',
    label: text('Accent color'),
    type: 'color',
    group: text('Appearance'),
    default: '#ff0000',
  },
  {
    key: 'title',
    label: text('Title'),
    type: 'text',
    group: text('Content'),
    default: 'Now playing',
    help: text('Shown above the song'),
  },
  {
    key: 'position',
    label: text('Position'),
    type: 'select',
    group: text('Content'),
    default: 'left',
    options: [
      { value: 'left', label: text('Left') },
      { value: 'right', label: text('Right') },
    ],
  },
  {
    key: 'parts',
    label: text('Parts'),
    type: 'multiselect',
    group: text('Content'),
    default: ['title'],
    options: [
      { value: 'title', label: text('Song title') },
      { value: 'artist', label: text('Artist') },
    ],
  },
  {
    key: 'colors',
    label: text('Colors'),
    type: 'json',
    group: text('Data'),
    default: '{"primary":"#112233","win31":{"enabled":false}}',
  },
  {
    key: 'steps',
    label: text('Steps'),
    type: 'json',
    group: text('Data'),
    default: [{ at: 1 }],
  },
  {
    key: 'badgeTexts',
    label: text('Badge texts'),
    type: 'list',
    group: text('Data'),
    default: ['Stoney_Eagle', 'NoMercy TV'],
  },
  {
    key: 'timing',
    label: text('Timing'),
    type: 'group',
    group: text('Data'),
    default: {
      open: 10,
      loop: true,
      name: 'badge',
      tags: ['one'],
      inner: { depth: 2 },
    },
  },
];

const widget = (
  id: string,
  name: string,
  over: Record<string, unknown> = {},
) => ({
  id,
  name,
  description: null,
  framework: 'vue',
  source: 'user',
  isEnabled: true,
  overlayUrl: null,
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

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'GET',
        path,
        body: undefined,
      });

      if (path.endsWith('/overlays/required'))
        return { data: { data: [] }, response: { status: 200, ok: true } };

      if (path.endsWith('/settings-schema')) {
        const id = String(options?.params?.path?.widgetId);

        if (schemaless.includes(id))
          return {
            error: { code: 'WIDGET_NO_SETTINGS_SCHEMA', message: 'no typed settings schema' },
            response: { status: 404, ok: false },
          };

        return {
          data: {
            data: {
              widgetKey: id,
              name: id,
              fields: schemas[id] ?? [],
              eventSubscriptions: [],
            },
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

      if (putRefusal !== null)
        return { error: { message: putRefusal }, response: { status: 400, ok: false } };

      const id = String(options?.params?.path?.widgetId);
      const body = options?.body as Record<string, unknown>;

      widgets = widgets.map((row) =>
        row.id === id
          ? { ...row, ...body }
          : row);

      return { data: { data: null }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'POST',
        path,
        body: options?.body,
      });

      if (testRefusal !== null)
        return { error: { message: testRefusal }, response: { status: 400, ok: false } };

      return { data: { data: testAnswer }, response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;
let router: Router;

beforeEach(() => {
  calls.length = 0;
  putRefusal = null;
  testRefusal = null;
  testAnswer = { delivered: true, attached: true };
  schemaless = [];

  widgets = [
    widget('w1', 'Now Playing', {
      settings: { size: 30, extra: 'kept' },
      eventSubscriptions: ['follow', 'channel.raid'],
    }),
    widget('w2', 'Raw', { settings: { speed: 5 } }),
    widget('w3', 'Bare', { settings: {} }),
    widget('w4', 'Sized', { settings: { width: 1920, height: 1080 } }),
  ];

  schemas = { w1: fields() };
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);

  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe(): void {}
      unobserve(): void {}
      disconnect(): void {}
    },
  );
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  vi.unstubAllGlobals();
  document.body.innerHTML = '';
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(url: string = '/app/overlays?id=w1', retry: boolean = false): Promise<void> {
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
          { queryClient: new QueryClient({ defaultOptions: { queries: { retry } } }) },
        ],
      ],
    },
  });

  await settle();
}

const settings = (): HTMLElement =>
  document.body.querySelector('[data-slot="overlay-settings"]') as HTMLElement;
const row = (key: string): HTMLElement =>
  settings().querySelector(`[data-setting="${key}"]`) as HTMLElement;
const input = (key: string): HTMLInputElement =>
  row(key).querySelector('input') as HTMLInputElement;
const saveButton = (): HTMLButtonElement =>
  settings().querySelector('[data-editor-save]') as HTMLButtonElement;
const changed = (key: string): boolean => row(key).dataset.changed === 'true';
const puts = (): Call[] => calls.filter((call) => call.method === 'PUT');

async function type(key: string, value: string): Promise<void> {
  const field = input(key);

  field.value = value;
  field.dispatchEvent(new Event('input', { bubbles: true }));
  field.dispatchEvent(new Event('change', { bubbles: true }));
  await settle();
}

const listRows = (key: string): HTMLInputElement[] => [
  ...row(key).querySelectorAll<HTMLInputElement>('[data-list-item] input'),
];

const listBox = (key: string, index: number): HTMLInputElement => {
  const box = listRows(key)[index];

  if (box === undefined)
    throw new Error(`no list row ${index} in ${key}`);

  return box;
};

const listButton = (key: string, name: string, index: number): HTMLButtonElement => {
  const button = row(key).querySelectorAll<HTMLButtonElement>(`[data-list-${name}]`)[index];

  if (button === undefined)
    throw new Error(`no ${name} button ${index} in ${key}`);

  return button;
};

async function typeInto(box: HTMLInputElement, value: string): Promise<void> {
  box.value = value;
  box.dispatchEvent(new Event('input', { bubbles: true }));
  box.dispatchEvent(new Event('change', { bubbles: true }));
  await settle();
}

describe('the overlay settings form', () => {
  it('shows the saved keys read-only when the bot has no schema (404), without waiting on retries', async () => {
    schemaless = ['w2'];
    await open('/app/overlays?id=w2', true);

    expect(settings().dataset.state).toBe('ready');
    expect(settings().querySelector('[data-slot="panel-loading"]')).toBeNull();
    expect(settings().querySelector('[data-slot="panel-error"]')).toBeNull();
    expect(settings().textContent).toContain('Speed');
    expect(settings().textContent).toContain('5');
  });

  it('says there are no settings when the bot has no schema and nothing is saved', async () => {
    schemaless = ['w3'];
    await open('/app/overlays?id=w3');

    expect(settings().dataset.state).toBe('empty');
    expect(settings().textContent).toContain(en.dashboard.overlays.detail.settings.none);
  });

  it('renders the control each field type asks for', async () => {
    await open();

    expect(row('showArt').querySelector('[role="switch"]')).not.toBeNull();
    const size = input('size');

    expect(size.type).toBe('number');
    expect([size.min, size.max, size.step]).toEqual(['10', '72', '2']);
    expect(size.value).toBe('30');
    expect(row('accent').querySelector('[data-swatch]')).not.toBeNull();
    expect(input('accent').value).toBe('#ff0000');
    expect(input('title').value).toBe('Now playing');
    expect(row('title').textContent).toContain('Shown above the song');
    expect(row('position').querySelector('[role="combobox"]')?.textContent).toContain('Left');
    const parts: HTMLButtonElement[] = [
      ...row('parts').querySelectorAll<HTMLButtonElement>('button'),
    ];

    expect(parts.map((b) => [b.textContent?.trim(), b.dataset.state])).toEqual([
      ['Song title', 'on'],
      ['Artist', 'off'],
    ]);

    // A JSON setting is never shown as raw JSON: an object gets a control per key, anything else says
    // where it is set.
    expect(settings().querySelector('textarea')).toBeNull();

    expect(
      (row('colors').querySelector('[data-group-key="primary"] input') as HTMLInputElement).value,
    ).toBe('#112233');

    (row('colors').querySelector('[data-group-key="win31"] [data-group-toggle]') as HTMLElement).click();
    await settle();

    expect(
      row('colors').querySelector('[data-group-key="win31"] [data-group-head] [role="switch"]'),
    ).not.toBeNull();

    expect(row('steps').textContent).toContain(en.dashboard.overlays.detail.settings.inCode);
    expect(settings().textContent).not.toContain('"at"');
    expect(settings().textContent).toContain('Appearance');
    expect(settings().textContent).toContain('Content');
  });

  it('folds each field\'s help into an info icon beside its name, never a line under it', async () => {
    await open();

    for (const [key, help] of [['title', 'Shown above the song'], ['showArt', 'The cover beside the song']]) {
      const info = row(key!).querySelector<HTMLElement>('[data-slot="field-info"]');

      expect(info?.textContent).toContain(help);
      expect(row(key!).querySelector('[data-row-description]')).toBeNull();
      expect(row(key!).querySelector('[data-setting-help]')).toBeNull();
    }

    // A field with no help gets no icon.
    expect(row('size').querySelector('[data-slot="field-info"]')).toBeNull();
  });

  it('holds a number inside its min and max', async () => {
    await open();

    await type('size', '100');
    expect(input('size').value).toBe('72');

    await type('size', '2');
    expect(input('size').value).toBe('10');
  });

  it('Reset puts the default back, clears the changed mark and leaves the form to save', async () => {
    await open();

    expect(changed('size')).toBe(true);

    expect(saveButton().disabled).toBe(true);

    (row('size').querySelector('[data-reset]') as HTMLButtonElement).click();
    await settle();

    expect(input('size').value).toBe('24');
    expect(changed('size')).toBe(false);
    expect(row('size').querySelector('[data-reset]')).toBeNull();
    expect(saveButton().disabled).toBe(false);
  });

  // Owner 2026-11-19: a change that needs a manual save must change the Save button visibly, in view.
  it('turns Save into the primary button once a change waits to be saved', async () => {
    await open();
    expect(saveButton().dataset.variant).toBe('outline');

    await type('title', 'Hello');

    expect(saveButton().dataset.variant).toBe('default');
  });

  it('Save sends the saved map with only the changed value merged over it', async () => {
    await open();
    expect(saveButton().disabled).toBe(true);

    await type('title', 'Hello');
    expect(saveButton().disabled).toBe(false);
    saveButton().click();
    await settle();

    expect(puts().map((call) => call.body)).toEqual([
      {
        settings: {
          size: 30,
          extra: 'kept',
          title: 'Hello',
        },
      },
    ]);

    expect(input('title').value).toBe('Hello');
    expect(saveButton().disabled).toBe(true);
    expect(settings().textContent).toContain(en.dashboard.overlays.detail.settings.saved);
  });

  it('a refused Save keeps the change, keeps Save on and says it was not saved', async () => {
    putRefusal = 'Settings refused';
    await open();

    await type('title', 'Hello');
    saveButton().click();
    await settle();

    expect(puts()).toHaveLength(1);
    expect(input('title').value).toBe('Hello');
    expect(saveButton().disabled).toBe(false);
    expect(settings().textContent).toContain(en.dashboard.overlays.detail.settings.failed);
  });

  it('without a schema shows the saved keys read-only, or says there are none', async () => {
    await open('/app/overlays?id=w2');

    expect(settings().textContent).toContain('Speed');
    expect(settings().textContent).toContain('5');
    expect(settings().querySelector('input')).toBeNull();
    expect(saveButton()).toBeNull();

    mounted?.unmount();
    await open('/app/overlays?id=w3');
    expect(settings().textContent).toContain(en.dashboard.overlays.detail.settings.none);
  });
});

describe('a settings field that belongs to one game type', () => {
  const dropFields = (): Field[] => [
    {
      key: 'gameType',
      label: text('Game type'),
      type: 'select',
      group: text('Content'),
      default: 'parachute',
      options: [
        { value: 'seedlingdrop', label: text('Coding Garden') },
        { value: 'parachute', label: text('PixelPlush') },
      ],
    },
    {
      key: 'hideAfterMs',
      label: text('Hide after'),
      type: 'number',
      group: text('Behavior'),
      default: 12000,
    },
    {
      key: 'seedlingdrop_pack_id',
      label: text('Coding Garden theme'),
      type: 'text',
      group: text('Appearance'),
      default: 'parachute',
      showWhenKey: 'gameType',
      showWhenValue: 'seedlingdrop',
    },
    {
      key: 'pack_id',
      label: text('PixelPlush theme'),
      type: 'text',
      group: text('Appearance'),
      default: 'parachute',
      showWhenKey: 'gameType',
      showWhenValue: 'parachute',
    },
  ];

  const has = (key: string): boolean => settings().querySelector(`[data-setting="${key}"]`) !== null;

  it('shows the shared fields and only the chosen type\'s fields; a missing type is PixelPlush', async () => {
    widgets = [widget('w5', 'Drop', { settings: {} })];
    schemas = { w5: dropFields() };
    await open('/app/overlays?id=w5');

    expect(has('gameType')).toBe(true);
    expect(has('hideAfterMs')).toBe(true);
    expect(has('pack_id')).toBe(true);
    expect(has('seedlingdrop_pack_id')).toBe(false);
  });

  it('shows the other type\'s fields when that type is saved, and keeps the hidden values on Save', async () => {
    widgets = [
      widget('w5', 'Drop', {
        settings: {
          gameType: 'seedlingdrop',
          pack_id: 'pixel-pack',
          seedlingdrop_pack_id: 'garden-pack',
        },
      }),
    ];

    schemas = { w5: dropFields() };
    await open('/app/overlays?id=w5');

    expect(has('seedlingdrop_pack_id')).toBe(true);
    expect(has('pack_id')).toBe(false);

    await type('hideAfterMs', '9000');
    saveButton().click();
    await settle();

    expect(puts().map((call) => call.body)).toEqual([
      {
        settings: {
          gameType: 'seedlingdrop',
          pack_id: 'pixel-pack',
          seedlingdrop_pack_id: 'garden-pack',
          hideAfterMs: 9000,
        },
      },
    ]);
  });
});

describe('switching the game type in the form', () => {
  it('keeps the values of both types when the picker goes to the other type and back', async () => {
    widgets = [
      widget('w6', 'Drop', {
        settings: {
          gameType: 'parachute',
          pack_id: 'pixel-pack',
          seedlingdrop_pack_id: 'garden-pack',
        },
      }),
    ];

    schemas = {
      w6: [
        {
          key: 'gameType',
          label: text('Game type'),
          type: 'select',
          group: text('Content'),
          default: 'parachute',
          options: [
            { value: 'seedlingdrop', label: text('Coding Garden') },
            { value: 'parachute', label: text('PixelPlush') },
          ],
        },
        {
          key: 'seedlingdrop_pack_id',
          label: text('Coding Garden theme'),
          type: 'text',
          group: text('Appearance'),
          default: 'parachute',
          showWhenKey: 'gameType',
          showWhenValue: 'seedlingdrop',
        },
        {
          key: 'pack_id',
          label: text('PixelPlush theme'),
          type: 'text',
          group: text('Appearance'),
          default: 'parachute',
          showWhenKey: 'gameType',
          showWhenValue: 'parachute',
        },
      ],
    };

    await open('/app/overlays?id=w6');

    // jsdom has no pointer capture or scrollIntoView, which the select popup calls.
    Object.assign(Element.prototype, {
      hasPointerCapture: () => false,
      setPointerCapture: () => undefined,
      releasePointerCapture: () => undefined,
      scrollIntoView: () => undefined,
    });

    const pick = async (label: string): Promise<void> => {
      const trigger = row('gameType').querySelector('[role="combobox"]') as HTMLElement;

      trigger.dispatchEvent(new PointerEvent('pointerdown', {
        bubbles: true,
        button: 0,
        pointerType: 'mouse',
      }));

      trigger.click();
      await settle();

      const option = [...document.body.querySelectorAll<HTMLElement>('[role="option"]')]
        .find((item) => item.textContent?.includes(label));

      if (option === undefined)
        throw new Error(`no option ${label}`);

      option.dispatchEvent(new PointerEvent('pointerup', {
        bubbles: true,
        button: 0,
        pointerType: 'mouse',
      }));

      option.click();
      await settle();
    };

    await pick('Coding Garden');
    expect(row('seedlingdrop_pack_id')).not.toBeNull();
    expect(settings().querySelector('[data-setting="pack_id"]')).toBeNull();
    await type('seedlingdrop_pack_id', 'new-garden');

    await pick('PixelPlush');
    expect(row('pack_id')).not.toBeNull();
    expect(settings().querySelector('[data-setting="seedlingdrop_pack_id"]')).toBeNull();

    saveButton().click();
    await settle();

    expect(puts().map((call) => call.body)).toEqual([
      {
        settings: {
          gameType: 'parachute',
          pack_id: 'pixel-pack',
          seedlingdrop_pack_id: 'new-garden',
        },
      },
    ]);
  });
});

describe('the Test button on a trigger row', () => {
  const testButton = (event: string): HTMLButtonElement =>
    document.body.querySelector(`[data-event="${event}"] [data-test]`) as HTMLButtonElement;
  const eventRow = (event: string): HTMLElement =>
    document.body.querySelector(`[data-event="${event}"]`) as HTMLElement;

  const detail = en.dashboard.overlays.detail.events;

  it('sends the event type to this overlay alone and says it was sent', async () => {
    await open();

    testButton('follow').click();
    await settle();

    expect(calls.filter((call) => call.method === 'POST')).toEqual([
      {
        method: 'POST',
        path: '/api/v{version}/channels/{channelId}/widgets/{widgetId}/test-event',
        body: { eventType: 'follow' },
      },
    ]);

    expect(eventRow('follow').textContent).toContain(detail.testSent);
  });

  it('says so when no browser source has the overlay open', async () => {
    testAnswer = { delivered: true, attached: false };
    await open();

    testButton('follow').click();
    await settle();

    expect(eventRow('follow').textContent).toContain(detail.testSentDetached);
    expect(eventRow('follow').textContent).not.toContain(detail.testSent);
  });

  it('says so when the overlay does not react to the event', async () => {
    testAnswer = { delivered: false, attached: false };
    await open();

    testButton('follow').click();
    await settle();

    expect(eventRow('follow').textContent).toContain(detail.testNotListening);
  });

  it('shows the reason when the bot refuses the test', async () => {
    testRefusal = 'Unknown event type.';
    await open();

    testButton('channel.raid').click();
    await settle();

    expect(eventRow('channel.raid').textContent).toContain('Unknown event type.');
    expect(eventRow('channel.raid').textContent).not.toContain(detail.testSent);
  });
});

describe('the detail body', () => {
  it('shows no empty preview and no module facts', async () => {
    await open('/app/overlays?id=w4');

    const detail = document.body.querySelector('[data-overlay-detail]') as HTMLElement;

    expect(detail.querySelector('[data-slot="overlay-preview"]')).toBeNull();
    expect(detail.textContent).not.toContain('The dashboard cannot draw this overlay yet');
    expect(detail.textContent).not.toContain('Module');
    expect(detail.textContent).not.toContain('https://');
  });

  it('edits a list field row by row and saves the list as an array of strings', async () => {
    await open();

    expect(listRows('badgeTexts').map((box) => box.value)).toEqual(['Stoney_Eagle', 'NoMercy TV']);

    await typeInto(listBox('badgeTexts', 0), 'Fillz');
    listButton('badgeTexts', 'add', 0).click();
    await settle();
    await typeInto(listBox('badgeTexts', 2), 'https://nomercy.tv');
    listButton('badgeTexts', 'down', 0).click();
    await settle();
    listButton('badgeTexts', 'remove', 0).click();
    await settle();

    expect(listRows('badgeTexts').map((box) => box.value)).toEqual(['Fillz', 'https://nomercy.tv']);

    expect(changed('badgeTexts')).toBe(true);

    saveButton().click();
    await settle();

    expect(puts().map((call) => call.body)).toEqual([
      {
        settings: {
          size: 30,
          extra: 'kept',
          badgeTexts: ['Fillz', 'https://nomercy.tv'],
        },
      },
    ]);
  });

  it('edits a group field in place and saves the whole nested object', async () => {
    await open();

    (row('timing').querySelector('[data-group-key="inner"] [data-group-toggle]') as HTMLElement).click();
    await settle();

    const open10 = row('timing').querySelector('[data-group-key="open"] input') as HTMLInputElement;
    const loop = row('timing').querySelector(
      '[data-group-key="loop"] [role="switch"]',
    ) as HTMLElement;
    const depth = row('timing').querySelector(
      '[data-group-key="inner"] [data-group-key="depth"] input',
    ) as HTMLInputElement;

    expect(open10.value).toBe('10');
    expect(loop.getAttribute('aria-checked')).toBe('true');

    await typeInto(open10, '12.5');
    loop.click();
    await typeInto(depth, '3');

    await typeInto(
      row('timing').querySelector('[data-list-item] input') as HTMLInputElement,
      'two',
    );

    saveButton().click();
    await settle();

    expect(puts().map((call) => call.body)).toEqual([
      {
        settings: {
          size: 30,
          extra: 'kept',
          timing: {
            open: 12.5,
            loop: false,
            name: 'badge',
            tags: ['two'],
            inner: { depth: 3 },
          },
        },
      },
    ]);
  });
});
