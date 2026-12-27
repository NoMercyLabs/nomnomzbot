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
import { createPinia, setActivePinia } from 'pinia';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { i18n } from '@/i18n';

import QuotesView from '../QuotesView.vue';
import en from '../i18n/en.json';

type QuoteRow = {
  id: string;
  number: number;
  text: string;
  quotedDisplayName: string | null;
  contextGame: string | null;
  quotedAt: string | null;
  createdAt: string;
};

const quote = (number: number, text: string, saidBy: string | null): QuoteRow => ({
  id: `q${number}`,
  number,
  text,
  quotedDisplayName: saidBy,
  contextGame: 'Elden Ring',
  quotedAt: '2026-10-01T12:00:00Z',
  createdAt: '2026-10-01T12:00:00Z',
});

let quotes: QuoteRow[] = [];
const calls: string[] = [];
const bodies: Record<string, unknown>[] = [];
const searches: (string | undefined)[] = [];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (
      path: string,
      init?: {
        params?: {
          query?: {
            Search?: string;
            Page?: number;
            PageSize?: number;
          };
        };
      },
    ) => {
      if (path.endsWith('/random'))
        return { data: { data: quotes.at(-1) }, response: { status: 200, ok: true } };

      // The category search of the game picker finds nothing.
      if (!path.endsWith('/quotes'))
        return { data: { data: [] }, response: { status: 200, ok: true } };

      searches.push(init?.params?.query?.Search);

      const search = init?.params?.query?.Search?.toLowerCase();
      const matching = quotes.filter((row) => !search || row.text.toLowerCase().includes(search));
      const page = init?.params?.query?.Page ?? 1;
      // The server never gives more than 100 on a page.
      const size = Math.min(init?.params?.query?.PageSize ?? 25, 100);

      return {
        data: {
          data: matching.slice((page - 1) * size, page * size),
          total: matching.length,
          hasMore: page * size < matching.length,
        },
        response: { status: 200, ok: true },
      };
    },
    POST: async (path: string, init: { body: Record<string, unknown> }) => {
      calls.push(`POST ${path}`);
      bodies.push(init.body);

      return { data: {}, response: { status: 200, ok: true } };
    },
    PUT: async (path: string, init: { body: Record<string, unknown> }) => {
      calls.push(`PUT ${path}`);
      bodies.push(init.body);

      return { data: {}, response: { status: 200, ok: true } };
    },
    DELETE: async (path: string, init: { params: { path: { number: number } } }) => {
      calls.push(`DELETE ${path} ${init.params.path.number}`);
      quotes = quotes.filter((row) => row.number !== init.params.path.number);

      return { data: {}, response: { status: 200, ok: true } };
    },
  },
}));

vi.mock('@/api/auth', () => ({
  useCurrentUser: () => ({ data: ref({ id: 'u-me' }) }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const held = vi.hoisted(() => ({ keys: null as Set<string> | null }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string) => held.keys === null || held.keys.has(key),
  }),
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  localStorage.clear();
  held.keys = null;
  calls.length = 0;
  bodies.length = 0;
  searches.length = 0;
  setActivePinia(createPinia());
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
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 400));
  await flushPromises();
}

let router: Router;

async function open(): Promise<QueryClient> {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });

  router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/quotes',
        name: 'dashboard-quotes',
        component: { template: '<div />' },
      },
      {
        path: '/app/elsewhere',
        component: { template: '<div />' },
      },
    ],
  });

  await router.push('/app/quotes');

  mounted = mount(QuotesView, {
    attachTo: document.body,
    global: { plugins: [i18n, router, [VueQueryPlugin, { queryClient }]] },
  });

  await settle();

  return queryClient;
}

async function fill(selector: string, value: string): Promise<void> {
  const input = document.querySelector<HTMLInputElement>(selector);

  if (!input)
    throw new Error(`missing ${selector}`);

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await flushPromises();
}

function submitDialog(): void {
  document
    .querySelector('form')
    ?.dispatchEvent(new Event('submit', { cancelable: true, bubbles: true }));
}

const rows = (): string[] =>
  Array.from(document.querySelectorAll('[data-quote-row]')).map((row) => row.textContent ?? '');

describe('QuotesView', () => {
  it('lists each quote with its number, text, speaker and game', async () => {
    quotes = [quote(2, 'Never again', 'Kitte'), quote(1, 'Hello chat', null)];
    await open();

    expect(rows()).toHaveLength(2);
    expect(rows()[0]).toContain('#2');
    expect(rows()[0]).toContain('Never again');
    expect(rows()[0]).toContain('Kitte');
    expect(rows()[0]).toContain('Elden Ring');
    expect(rows()[1]).not.toContain('Kitte');
  });

  it('searches on the server with the typed text', async () => {
    quotes = [quote(2, 'Never again', 'Kitte'), quote(1, 'Hello chat', null)];
    await open();

    await fill('[data-quote-search] input[type="search"]', 'hello');
    await settle();

    expect(searches).toContain('hello');
    expect(rows()).toHaveLength(1);
    expect(rows()[0]).toContain('Hello chat');
  });

  it('adds a quote with the signed-in user as author and no date when the field is empty', async () => {
    quotes = [];
    await open();

    document.querySelector<HTMLElement>('[data-quote-new]')?.click();
    await settle();
    await fill('[data-quote-text]', 'A new line');
    await fill('[data-quote-said-by]', ' Bamo ');
    submitDialog();
    await settle();

    expect(calls).toEqual(['POST /api/v{version}/quotes']);

    expect(bodies[0]).toEqual({
      text: 'A new line',
      quotedDisplayName: 'Bamo',
      contextGame: null,
      quotedAt: null,
      createdByUserId: 'u-me',
    });
  });

  it('shows the category picker for the game in the new quote dialog', async () => {
    quotes = [];
    await open();

    document.querySelector<HTMLElement>('[data-quote-new]')?.click();
    await settle();

    expect(document.querySelector('[data-quote-game] [data-field="category-search"]')).not.toBeNull();
  });

  // Stoney 2026-12-06: "i asked for 1 uniform ui". Like Commands, a row opens its record beside the list.
  it('opens a quote beside the list, edits it by its number and sends the date it was said', async () => {
    quotes = [quote(7, 'Old line', 'Kitte')];
    await open();

    expect(document.body.querySelector('[data-slot="list-detail-detail"]')).toBeNull();

    document.querySelector<HTMLElement>('[data-quote-row]')?.click();
    await settle();

    expect(router.currentRoute.value.query.quote).toBe('q7');

    expect(document.querySelector<HTMLTextAreaElement>('[data-quote-editor] [data-quote-text]')?.value).toBe(
      'Old line',
    );

    await fill('[data-quote-editor] [data-quote-text]', 'New line');
    document.querySelector<HTMLElement>('[data-editor-save]')?.click();
    await settle();

    expect(calls).toEqual(['PUT /api/v{version}/quotes/{number}']);

    expect(bodies[0]).toMatchObject({
      text: 'New line',
      quotedDisplayName: 'Kitte',
      contextGame: 'Elden Ring',
    });

    expect(bodies[0]).not.toHaveProperty('createdByUserId');
    expect(typeof bodies[0]?.quotedAt).toBe('string');
  });

  describe('typed work in the open quote', () => {
    const textField = (): HTMLTextAreaElement =>
      document.querySelector<HTMLTextAreaElement>('[data-quote-editor] [data-quote-text]')!;
    const askOpen = (): boolean => document.querySelector('[data-unsaved-ask]') !== null;
    const clickRow = (text: string): void =>
      Array.from(document.querySelectorAll<HTMLElement>('[data-quote-row]'))
        .find((row) => row.textContent?.includes(text))
        ?.click();

    async function answer(choice: 'save' | 'discard' | 'stay'): Promise<void> {
      document.querySelector<HTMLElement>(`[data-unsaved-${choice}]`)?.click();
      await settle();
    }

    async function typeInOpenQuote(): Promise<void> {
      quotes = [quote(8, 'Other line', null), quote(7, 'Old line', 'Kitte')];
      await open();
      clickRow('Old line');
      await settle();
      await fill('[data-quote-editor] [data-quote-text]', 'Half typed');
    }

    it('asks before another row opens, and Stay keeps the text and the open quote', async () => {
      await typeInOpenQuote();
      clickRow('Other line');
      await settle();

      expect(askOpen()).toBe(true);
      expect(router.currentRoute.value.query.quote).toBe('q7');

      await answer('stay');

      expect(askOpen()).toBe(false);
      expect(textField().value).toBe('Half typed');
      expect(router.currentRoute.value.query.quote).toBe('q7');
      expect(calls).toEqual([]);
    });

    it('opens the other row after Discard without saving, and after Save sends the text first', async () => {
      await typeInOpenQuote();
      clickRow('Other line');
      await settle();
      await answer('discard');

      expect(router.currentRoute.value.query.quote).toBe('q8');
      expect(calls).toEqual([]);

      await router.replace({ query: { quote: 'q7' } });
      await settle();
      await fill('[data-quote-editor] [data-quote-text]', 'Kept line');
      clickRow('Other line');
      await settle();
      await answer('save');

      expect(calls).toEqual(['PUT /api/v{version}/quotes/{number}']);
      expect(bodies[0]).toMatchObject({ text: 'Kept line' });
      expect(router.currentRoute.value.query.quote).toBe('q8');
    });

    it('asks on Escape and on a route change, and Stay keeps the text', async () => {
      await typeInOpenQuote();
      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle();

      expect(askOpen()).toBe(true);
      expect(router.currentRoute.value.query.quote).toBe('q7');

      await answer('stay');
      const leaving = router.push('/app/elsewhere');

      await settle();

      expect(askOpen()).toBe(true);

      await answer('stay');
      await leaving;

      expect(router.currentRoute.value.path).toBe('/app/quotes');
      expect(textField().value).toBe('Half typed');
    });

    it('closes the quote without asking while nothing was typed', async () => {
      quotes = [quote(7, 'Old line', 'Kitte')];
      await open();
      clickRow('Old line');
      await settle();

      expect(router.currentRoute.value.query.quote).toBe('q7');

      document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      await settle();

      expect(askOpen()).toBe(false);
      expect(router.currentRoute.value.query.quote).toBeUndefined();
    });
  });

  describe('the game of a quote', () => {
    const editorSearch = '[data-quote-editor] [data-field="category-search"]';

    async function openQuote(): Promise<void> {
      quotes = [quote(7, 'Old line', 'Kitte')];
      await open();
      document.querySelector<HTMLElement>('[data-quote-row]')?.click();
      await settle();
    }

    async function save(): Promise<void> {
      document.querySelector<HTMLElement>('[data-editor-save]')?.click();
      await settle();
    }

    // Only the quotes words are loaded by the route: the picker brings the words it needs.
    it('shows words in the game picker, not text keys', async () => {
      await openQuote();

      const input = document.querySelector<HTMLInputElement>(editorSearch);

      expect(input?.placeholder).toBe('Search for a category');
    });

    it('removes the game and saves it as null', async () => {
      await openQuote();
      document.querySelector<HTMLElement>('[data-quote-editor] [data-category-clear]')?.click();
      await settle();
      await save();

      expect(bodies[0]).toMatchObject({ contextGame: null });
    });

    it('puts the search field first, so it lines up with the field beside it', async () => {
      await openQuote();

      const current = document.querySelector(
        '[data-quote-editor] [data-category-clear]',
      )?.parentElement;

      expect(current?.classList.contains('order-last')).toBe(true);
    });

    it('counts typed game text as unsaved and sends it on save', async () => {
      await openQuote();
      await fill(editorSearch, 'Hollow Knight');

      expect(document.querySelector('[data-unsaved]')?.textContent).not.toBe('');

      await save();

      expect(bodies[0]).toMatchObject({ contextGame: 'Hollow Knight' });
    });
  });

  it('shows all 150 quotes after two presses of Show more', async () => {
    quotes = Array.from({ length: 150 }, (_, index) =>
      quote(150 - index, `Line ${index}`, null));

    await open();

    for (let press = 0; press < 2; press += 1) {
      document.querySelector<HTMLElement>('[data-slot="show-more"]')?.click();
      await settle();
    }

    expect(rows()).toHaveLength(150);
    expect(document.querySelector('[data-slot="show-more"]')).toBeNull();
  });

  it('leaves no unsaved mark after saving a random quote outside the loaded rows', async () => {
    quotes = Array.from({ length: 60 }, (_, index) =>
      quote(60 - index, `Line ${index}`, null));

    await open();
    document.querySelector<HTMLElement>('[data-quote-random]')?.click();
    await settle();
    await fill('[data-quote-editor] [data-quote-text]', 'Changed line ');
    document.querySelector<HTMLElement>('[data-editor-save]')?.click();
    await settle();

    expect(calls).toEqual(['PUT /api/v{version}/quotes/{number}']);
    expect(document.querySelector('[data-unsaved]')?.textContent).toBe('');
  });

  it('refuses an empty quote and says why, without saving', async () => {
    quotes = [];
    await open();

    document.querySelector<HTMLElement>('[data-quote-new]')?.click();
    await settle();
    submitDialog();
    await settle();

    expect(calls).toEqual([]);
    expect(document.body.textContent).toContain(en.dashboard.quotes.dialog.problem.textRequired);
  });

  it('deletes the open quote after the confirm and the row goes away', async () => {
    quotes = [quote(3, 'Gone soon', 'Kitte')];
    await open();

    document.querySelector<HTMLElement>('[data-quote-row]')?.click();
    await settle();
    document.querySelector<HTMLElement>('[data-editor-delete]')?.click();
    await settle();

    expect(calls).toEqual([]);

    document.querySelector<HTMLElement>('[data-confirm-action]')?.click();
    await settle();

    expect(calls).toEqual(['DELETE /api/v{version}/quotes/{number} 3']);
    expect(rows()).toHaveLength(0);
  });

  // Mobile ledger: the header row was 417 px wide at 390; the Random button is icon-only below md.
  it('keeps the Random button named for screen readers while its words hide below md', async () => {
    await open();

    const button = document.querySelector<HTMLElement>('[data-quote-random]')!;

    expect(button.getAttribute('aria-label')).toBe('Random quote');
    expect(button.className).toContain('max-md:button-icon-only');
  });

  it('opens a random quote from the server beside the list', async () => {
    quotes = [quote(5, 'Pick me', 'Kitte')];
    await open();

    document.querySelector<HTMLElement>('[data-quote-random]')?.click();
    await settle();

    expect(router.currentRoute.value.query.quote).toBe('q5');

    expect(document.querySelector<HTMLTextAreaElement>('[data-quote-editor] [data-quote-text]')?.value).toBe(
      'Pick me',
    );
  });

  it('leads each row with its number as a muted tabular column beside the text block', async () => {
    quotes = [quote(2, 'Never again', 'Kitte')];
    await open();

    const body = document.querySelector('[data-quote-row]');
    const lead = body?.firstElementChild;

    expect(body?.getAttribute('data-slot')).toBe('summary-row-body');
    expect(lead?.textContent).toBe('#2');
    expect(lead?.classList.contains('tabular-nums')).toBe(true);
    expect(lead?.classList.contains('text-muted-foreground')).toBe(true);
    expect(lead?.nextElementSibling?.getAttribute('data-slot')).toBe('summary-row-text');
  });

  it('puts the quote on the title line and the speaker, game and date on the detail line', async () => {
    quotes = [quote(2, 'Never again', 'Kitte')];
    await open();

    const body = document.querySelector('[data-quote-row]');
    const title = body?.querySelector('[data-slot="summary-row-title"]');
    const detail = title?.nextElementSibling;

    expect(title?.textContent).toBe('Never again');
    expect(detail?.textContent).toContain('Kitte');
    expect(detail?.textContent).toContain('Elden Ring');
  });

  it('lets a row fill its width before a line wraps', async () => {
    quotes = [quote(2, 'Never again', 'Kitte')];
    await open();

    const body = document.querySelector('[data-quote-row]');

    expect(body?.classList.contains('**:text-pretty')).toBe(true);
  });

  it('keeps the rows free of edit and delete buttons: the open quote carries them', async () => {
    quotes = [quote(2, 'Never again', 'Kitte')];
    await open();

    const body = document.querySelector('[data-quote-row]');

    expect(body?.tagName).toBe('BUTTON');
    expect(body?.parentElement?.querySelector('[data-slot="summary-row-trailing"]')).toBeNull();
    expect(document.querySelector('[data-row-edit], [data-row-delete]')).toBeNull();
  });

  it('draws Add quote as the page create button, the one primary action', async () => {
    await open();

    const add = document.querySelector('[data-slot="page-create"] [data-quote-new]');

    expect(add).not.toBeNull();
    expect(add?.getAttribute('data-variant')).toBe('default');
  });

  it('shows a reader the quotes but no add, save or delete button', async () => {
    held.keys = new Set(['quotes:read']);
    quotes = [quote(2, 'Never again', 'Kitte')];
    await open();

    expect(document.querySelectorAll('[data-quote-row]').length).toBeGreaterThan(0);
    expect(document.querySelector('[data-quote-random]')).not.toBeNull();

    document.querySelector<HTMLElement>('[data-quote-row]')?.click();
    await settle();

    const writeControls = ['[data-quote-new]', '[data-editor-save]', '[data-editor-delete]'];
    const shown = writeControls.filter((selector) => document.querySelector(selector) !== null);

    expect(shown).toEqual([]);
  });
});
