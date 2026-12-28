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
import { createMemoryHistory, createRouter } from 'vue-router';

import { chooseSort } from '@/__tests__/listSortMenu';
import { laptopWidth, phoneWidth, setWidth } from '@/__tests__/viewport';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import VoiceTriggersView from '../VoiceTriggersView.vue';

type Options = {
  params?: { path?: Record<string, unknown> };
  body?: Record<string, unknown>;
};
type Call = {
  method: string;
  id: unknown;
  body: Record<string, unknown> | undefined;
};
type Row = Record<string, unknown>;

const calls: Call[] = [];
let rows: Row[] = [];
let refusePatch: string | null = null;
let listenerOpen = false;
let held: string[] = ['voicetriggers:read', 'voicetriggers:write'];

const voice = (id: string, overrides: Row = {}) => ({
  id,
  word: `word ${id}`,
  isEnabled: true,
  startingCount: 0,
  currentCount: 7,
  cooldownSeconds: 5,
  stickerAssetId: null,
  stickerImageUrl: null,
  lastFiredAt: null,
  createdAt: '2026-10-01T10:00:00Z',
  updatedAt: '2026-10-01T10:00:00Z',
  ...overrides,
}) as const satisfies Row;

type Answer = { response: { status: number; ok: boolean }; error?: unknown };

function write(method: string, options?: Options): Answer {
  const id = options?.params?.path?.triggerId;

  calls.push({
    method,
    id,
    body: options?.body,
  });

  if (method === 'PATCH' && refusePatch)
    return { error: { message: refusePatch }, response: { status: 400, ok: false } };

  if (method === 'PATCH') {
    rows = rows.map((row) =>
      row.id === id
        ? { ...row, ...options?.body }
        : row);
  }

  if (method === 'DELETE') {
    rows = rows.filter((row) => row.id !== id);
  }

  if (method === 'POST') {
    rows.push(voice('new', options?.body));
  }

  return { response: { status: 200, ok: true } };
}

function read(path: string): unknown {
  if (path.endsWith('/roles/effective/me'))
    return { heldActionKeys: held };

  if (path.endsWith('/voice-triggers'))
    return rows;

  if (path.endsWith('/listener-link'))
    return 'https://example.test/voice';

  if (path.endsWith('/listener-state'))
    return listenerOpen;

  return [];
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: { data: read(path) },
      response: { status: 200, ok: true },
    }),
    POST: async (path: string, options?: Options) => {
      if (path.endsWith('/assets')) {
        const asset = {
          id: 'asset-new',
          displayName: 'nom',
          kind: 'image',
        };

        return { data: { data: asset }, response: { status: 200, ok: true } };
      }

      return write('POST', options);
    },
    PATCH: async (_path: string, options?: Options) => write('PATCH', options),
    DELETE: async (_path: string, options?: Options) => write('DELETE', options),
  },
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  setWidth(laptopWidth);
  calls.length = 0;
  rows = [voice('a'), voice('b', { isEnabled: false })];
  refusePatch = null;
  held = ['voicetriggers:read', 'voicetriggers:write'];
  listenerOpen = false;
  pinia = createPinia();
  setActivePinia(pinia);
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

async function open(): Promise<void> {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/app/voice-triggers', component: { template: '<div />' } }],
  });

  await router.push('/app/voice-triggers');

  const queries = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  mounted = mount(VoiceTriggersView, {
    attachTo: document.body,
    global: { plugins: [i18n, pinia, router, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await settle();
}

const words = (): (string | undefined)[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-voice-row]')].map(
    (row) => row.dataset.voiceWord,
  );
const rowOf = (word: string): HTMLElement =>
  document.body.querySelector(`[data-voice-word="${word}"]`) as HTMLElement;
const buttonByText = (label: string): HTMLButtonElement =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  ) as HTMLButtonElement;
const field = (label: string): HTMLInputElement =>
  document.body.querySelector(`[aria-label="${label}"]`) as HTMLInputElement;

async function type(el: HTMLInputElement, value: string): Promise<void> {
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function click(el: HTMLElement): Promise<void> {
  el.click();
  await settle();
}

const patches = (): Call[] => calls.filter((call) => call.method === 'PATCH');

describe('Voice triggers tab', () => {
  it('lists the voice triggers of the channel with their counts', async () => {
    await open();

    expect(words()).toEqual(['word a', 'word b']);
    expect(rowOf('word a').textContent).toContain('Heard 7 times');
  });

  // Owner 2026-12-06, a shot of this list with no search and no sort: "dude.... CONSISTENCY!!!!!!".
  it('sorts from the list head and searches the list by word, like every list page', async () => {
    rows = [
      voice('a', { lastFiredAt: '2026-10-05T10:00:00Z' }),
      voice('b', { currentCount: 17 }),
    ];

    await open();

    const head = document.body.querySelector<HTMLElement>('[data-slot="panel-card"] header')!;

    expect(head.querySelector('[data-list-sort]')).not.toBeNull();
    expect(document.body.querySelector('[data-slot="page-bar"] [data-list-sort]')).toBeNull();

    await chooseSort('Most used', head);
    expect(words()).toEqual(['word b', 'word a']);

    await chooseSort('Last run', head);
    expect(words()).toEqual(['word a', 'word b']);

    await type(document.body.querySelector<HTMLInputElement>('input[type="search"]')!, 'word b');
    expect(words()).toEqual(['word b']);
  });

  it('keeps the list head to its title and search, with the listener link in the page header', async () => {
    await open();

    const head = document.body.querySelector('[data-voice-list]')!;

    expect(head.querySelector('[data-voice-listener-link]')).toBeNull();
    expect(document.body.querySelector('header [data-voice-listener-link]')).not.toBeNull();
  });

  it('sends only the changed fields in a PATCH', async () => {
    await open();
    await click(rowOf('word a'));
    await type(field('Seconds between counts'), '90');
    await click(buttonByText('Save changes'));

    expect(patches()).toEqual([
      {
        method: 'PATCH',
        id: 'a',
        body: { cooldownSeconds: 90 },
      },
    ]);
  });

  it('duplicates a voice trigger as a switched-off copy with the same cooldown and sticker', async () => {
    rows = [voice('a', { cooldownSeconds: 30, stickerAssetId: 'sticker-1' })];

    await open();
    await click(rowOf('word a'));
    await click(buttonByText('Duplicate'));

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);

    expect(posts[0]!.body).toEqual({
      word: 'word a copy',
      isEnabled: false,
      cooldownSeconds: 30,
      stickerAssetId: 'sticker-1',
    });
  });

  it('saves the Enabled switch at once as the one changed field', async () => {
    await open();
    await click(rowOf('word a'));
    await click(document.body.querySelector('[data-voice-editor] [role="switch"]') as HTMLElement);

    expect(patches()).toEqual([
      {
        method: 'PATCH',
        id: 'a',
        body: { isEnabled: false },
      },
    ]);
  });

  it('turns a trigger off with the switch on its row, like Commands', async () => {
    await open();
    await click(rowOf('word a').parentElement?.querySelector('[role="switch"]') as HTMLElement);

    expect(patches()).toEqual([
      {
        method: 'PATCH',
        id: 'a',
        body: { isEnabled: false },
      },
    ]);

    expect(document.body.querySelector('[data-voice-editor]')).toBeNull();
  });

  it('says why when the bot refuses the switch of a row', async () => {
    refusePatch = 'The trigger is locked.';
    await open();
    await click(rowOf('word a').parentElement?.querySelector('[role="switch"]') as HTMLElement);

    expect(document.body.querySelector('[data-action-error]')?.textContent).toContain('The trigger is locked.');
  });

  it('keeps the draft and shows the reason when the bot refuses the save', async () => {
    refusePatch = 'Word already used';
    await open();
    await click(rowOf('word a'));
    await type(field('Word to listen for'), 'changed');
    await click(buttonByText('Save changes'));

    expect(document.body.querySelector('[data-voice-editor] [role="alert"]')?.textContent).toContain(
      'Word already used',
    );

    expect(field('Word to listen for').value).toBe('changed');
  });

  it('creates a voice trigger with its starting count and refetches the list', async () => {
    await open();
    await click(buttonByText('New voice trigger'));
    await type(field('Word to listen for'), 'nomnom');
    await type(field('Start counting at'), '12');
    await click(buttonByText('Create voice trigger'));

    expect(calls.filter((call) => call.method === 'POST')[0]!.body).toEqual({
      word: 'nomnom',
      startingCount: 12,
      cooldownSeconds: 5,
    });

    expect(words()).toContain('nomnom');
  });

  it('refuses an empty word without calling the bot', async () => {
    await open();
    await click(buttonByText('New voice trigger'));
    await click(buttonByText('Create voice trigger'));

    expect(calls).toHaveLength(0);
    expect(document.body.querySelector('[data-slot="field-error"]')?.textContent.trim()).toBe('Fill this in.');
  });

  it('deletes a voice trigger only after the confirm and refetches the list', async () => {
    await open();
    await click(rowOf('word a'));
    await click(buttonByText('Delete'));

    expect(calls.filter((call) => call.method === 'DELETE')).toHaveLength(0);

    await click(buttonByText('Delete voice trigger'));

    expect(calls.filter((call) => call.method === 'DELETE').map((call) => call.id)).toEqual(['a']);
    expect(words()).toEqual(['word b']);
  });

  it('has no edit or delete buttons on the rows, like Commands', async () => {
    await open();

    expect(words()).toContain('word a');
    expect(document.body.querySelector('[data-row-edit], [data-row-delete]')).toBeNull();
  });
});

describe('Voice triggers phone editor', () => {
  it('lets a phone user leave the open editor with a Back link that returns to the list', async () => {
    setWidth(phoneWidth);
    await open();
    await click(rowOf('word a'));

    const back = document.body.querySelector<HTMLElement>('[data-detail-back]');

    expect(back?.textContent).toContain('Back to the list');
    expect(document.body.querySelector('[data-voice-editor]')).not.toBeNull();

    back!.click();
    await settle();

    expect(document.body.querySelector('[data-voice-editor]')).toBeNull();
    expect(document.body.querySelector('[data-detail-back]')).toBeNull();
    expect(words()).toEqual(['word a', 'word b']);

    setWidth(laptopWidth);
  });
});

describe('Voice triggers permission gating', () => {
  // Like every page: New stays in place for a reader, switched off with the reason.
  it('shows a reader the list, New switched off, and no editor on a picked row', async () => {
    held = ['voicetriggers:read'];
    await open();
    await click(rowOf('word a'));

    expect(words()).toEqual(['word a', 'word b']);
    expect(buttonByText('New voice trigger').disabled).toBe(true);
    expect(document.body.querySelector('[data-voice-editor]')).toBeNull();
  });

  it('shows a person with voicetriggers:write the New voice trigger button and the editor', async () => {
    await open();
    await click(rowOf('word a'));

    expect(buttonByText('New voice trigger')).toBeDefined();
    expect(document.body.querySelector('[data-voice-editor]')).not.toBeNull();
  });

  it('hides the first-trigger button in the empty list from a reader', async () => {
    held = ['voicetriggers:read'];
    rows = [];
    await open();

    expect(buttonByText('Make the first voice trigger')).toBeUndefined();
  });
});

describe('VoiceTriggersView header listener', () => {
  it('opens the listener link in a popup window from the header Popout button', async () => {
    const popup = vi.spyOn(window, 'open').mockReturnValue(null);

    await open();

    const header = document.body.querySelector('[data-voice-listener-header]') as HTMLElement;
    const button = header.querySelector<HTMLButtonElement>('[data-voice-listener-popout]') as HTMLButtonElement;

    button.click();

    expect(popup).toHaveBeenCalledWith('https://example.test/voice', 'nnz-voice-listener', 'popup,width=520,height=560');
    popup.mockRestore();
  });

  it('shows the latest heard match beside the Popout button', async () => {
    rows = [voice('a', { lastFiredAt: '2020-01-01T00:00:00Z' }), voice('b', { lastFiredAt: new Date().toISOString() })];
    await open();

    const header = document.body.querySelector('[data-voice-listener-header]') as HTMLElement;
    const status = header.querySelector('[data-voice-listener-status]') as HTMLElement;

    expect(header.querySelector('[data-voice-listener-last]')?.textContent?.trim())
      .toBe('Last match: just now');

    // A past match is history, not proof a listener tab is open now.
    expect(status.textContent?.trim()).toBe('Listener closed');
    expect(status.dataset.tone).toBe('off');
  });

  it('says the listener is open when the bot hears from its tab', async () => {
    listenerOpen = true;
    await open();

    const status = document.body.querySelector('[data-voice-listener-status]') as HTMLElement;

    expect(status.textContent?.trim()).toBe('Listener open');
    expect(status.dataset.tone).toBe('ok');
  });

  it('moves the listener and the new button into the frame footer on a phone', async () => {
    setWidth(phoneWidth);

    // The frame's footer stand-in from vitest.setup.ts.
    const footer = document.body.querySelector('[data-slot=frame-action-footer]') as HTMLElement;

    await open();

    expect(footer.textContent).toContain('New voice trigger');
    expect(footer.textContent).toContain('Popout listener');
    expect(document.body.querySelector('header')?.textContent).not.toContain('New voice trigger');

    setWidth(laptopWidth);
  });

  it('keeps the listener and the new button in the header from the tablet width up', async () => {
    setWidth(laptopWidth);
    await open();

    expect(document.body.querySelector('header')?.textContent).toContain('New voice trigger');
    expect(document.body.querySelector('header')?.textContent).toContain('Popout listener');
  });
});

describe('Voice triggers typed work', () => {
  const ask = (): Element | null => document.body.querySelector('[data-unsaved-ask]');

  it('asks before another row replaces a dirty draft, and keeps it on Keep editing', async () => {
    await open();
    await click(rowOf('word a'));
    await type(field('Word to listen for'), 'changed');
    await click(rowOf('word b'));

    expect(ask()).not.toBeNull();

    await click(document.body.querySelector('[data-unsaved-stay]') as HTMLElement);

    expect(field('Word to listen for').value).toBe('changed');
  });

  it('deletes a row with a dirty draft without asking about the draft', async () => {
    await open();
    await click(rowOf('word a'));
    await type(field('Word to listen for'), 'changed');
    await click(buttonByText('Delete'));
    await click(buttonByText('Delete voice trigger'));

    expect(ask()).toBeNull();
    expect(words()).toEqual(['word b']);
  });

  it('leaves the list on screen when a reader on a phone taps a word', async () => {
    held = ['voicetriggers:read'];
    setWidth(phoneWidth);
    await open();
    await click(rowOf('word a'));

    const list = document.body.querySelector('[data-slot="list-detail-list"]') as HTMLElement;

    expect(list.classList.contains('max-md:hidden')).toBe(false);
  });

  it('moves the last match label on as time passes', async () => {
    vi.useFakeTimers({
      toFake: [
        'Date',
        'setInterval',
        'clearInterval',
      ],
    });

    try {
      rows = [voice('a', { lastFiredAt: new Date().toISOString() })];
      await open();

      const last = document.body.querySelector('[data-voice-listener-last]') as HTMLElement;

      expect(last.textContent?.trim()).toBe('Last match: just now');

      vi.advanceTimersByTime(3 * 60_000);
      await settle();

      expect(last.textContent?.trim()).toContain('3 minutes ago');
    } finally {
      vi.useRealTimers();
    }
  });

  it('offers no upload to a person who may not add files', async () => {
    await open();
    await click(rowOf('word a'));

    expect(document.body.querySelector('[data-voice-editor] input[type="file"]')).toBeNull();
  });

  it('selects a sticker that is uploaded from the field', async () => {
    held = ['voicetriggers:read', 'voicetriggers:write', 'sounds:write'];
    await open();
    await click(rowOf('word a'));

    const input = document.body.querySelector<HTMLInputElement>(
      '[data-voice-editor] input[type="file"]',
    )!;

    expect(input.accept).toBe('image/*');

    // The upload button loads its words when it first mounts; its label is empty until they arrive.
    const label = (): string | undefined =>
      document.body.querySelector('[data-asset-upload]')?.textContent?.trim();

    await vi.waitFor(() => expect(label()).toBe('Upload a picture'));

    Object.defineProperty(input, 'files', {
      value: [new File(['x'], 'nom.png', { type: 'image/png' })],
    });

    input.dispatchEvent(new Event('change'));
    await settle();
    await click(buttonByText('Save changes'));

    expect(patches()).toEqual([
      {
        method: 'PATCH',
        id: 'a',
        body: { stickerAssetId: 'asset-new' },
      },
    ]);
  });
});
