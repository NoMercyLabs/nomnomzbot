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
import { toast } from 'vue-sonner';
import { createMemoryHistory, createRouter, createWebHistory, type Router, type RouterHistory } from 'vue-router';

import { position, pressBack } from '@/__tests__/backHistory';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { i18n } from '@/i18n';

import ScriptRunsPanel from '../components/ScriptRunsPanel.vue';
import type { SessionRun } from '../components/sessionRun';
import ScriptsView from '../ScriptsView.vue';
import en from '../i18n/en.json';

type Options = {
  params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
  body?: unknown;
};
type Call = {
  method: string;
  path: string;
  body: unknown;
  id: string;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: {
    status: number;
    ok: boolean;
    headers?: Headers;
  };
};

const REFUSAL: string = 'Custom code is switched off for this channel.';

const WORKED = {
  success: true,
  error: null,
  durationMs: 42,
  hostCallCount: 1,
  capturedEffects: [],
  chatOutput: ['hello'],
  log: [],
  variablesSet: null,
  console: null,
  timeline: [
    {
      seq: 1,
      kind: 'start',
      text: 'Started: chat message',
    },
  ],
} as const satisfies Record<string, unknown>;
const BROKE = {
  ...WORKED,
  success: false,
  error: 'ReferenceError: raider is not defined',
  durationMs: 7,
  timeline: [
    {
      seq: 1,
      kind: 'start',
      text: 'Started: chat message',
    },
    {
      seq: 2,
      kind: 'error',
      text: 'Stopped with an error',
    },
  ],
  capturedEffects: [{ name: 'chat.send', argsPreview: '"hi"' }],
  errorPosition: {
    file: 'index.ts',
    line: 4,
    column: 42,
  },
} as const satisfies Record<string, unknown>;

const calls: Call[] = [];
let testResult: Record<string, unknown> = WORKED;
let testLimited: boolean = false;
let scripts: Record<string, unknown>[] = [];
let refused: boolean = false;
let blast: Record<string, unknown> = {
  categories: [],
  isMinimum: false,
  totalReferences: 0,
};
let detailExtra: Record<string, unknown> = {};
let scriptTime: number = 1_800_000;
let createRefusal: Record<string, unknown> | null = null;
let projectRefused: boolean = false;
let versions: Record<string, unknown>[] = [];

const PLAN_NOTICE: string = 'Code scripts need the Base plan.';

const limitRow = (limit: number) => ({
  limitKey: 'sandbox_exec_ms',
  class: 0,
  displayName: 'Script CPU time per month',
  currentCount: 0,
  limit,
  safetyBaseline: 0,
}) as const satisfies Record<string, unknown>;

const script = (
  id: string,
  name: string,
  over: Record<string, unknown> = {},
) => ({
  id,
  name,
  description: `${name} description`,
  isEnabled: true,
  currentVersion: 1,
  currentValidationStatus: 'valid',
  lastRuntimeError: null,
  lastRanAt: '2026-10-12T20:00:00Z',
  createdAt: '2026-01-01T10:00:00Z',
  updatedAt: '2026-01-01T10:00:00Z',
  ...over,
}) as const satisfies Record<string, unknown>;

// The bot sends the newest edit first; the last runs are in another order, so each sort key shows its own order.
const fixtures = (): Record<string, unknown>[] => [
  script('s1', 'Hype Train Banner', { updatedAt: '2026-01-04T10:00:00Z' }),
  script('s2', 'Raid Welcome', {
    lastRuntimeError: 'ReferenceError: raider is not defined',
    lastRanAt: '2026-10-14T20:00:00Z',
    updatedAt: '2026-01-03T10:00:00Z',
  }),
  script('s3', 'Quote Keeper', {
    isEnabled: false,
    lastRanAt: null,
    updatedAt: '2026-01-02T10:00:00Z',
  }),
  script('s4', 'Clip Poster', {
    isEnabled: false,
    description: 'Posts new clips',
    lastRanAt: '2026-10-13T20:00:00Z',
  }),
];

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options): Promise<Answer> => {
      const id = String(options?.params?.path?.id ?? '');

      calls.push({
        method: 'GET',
        path,
        body: undefined,
        id,
      });

      if (refused)
        return {
          error: { message: REFUSAL },
          response: { status: 403, ok: false },
        };

      if (path.endsWith('/billing/limits'))
        return { data: { data: [limitRow(scriptTime)] }, response: { status: 200, ok: true } };

      if (path.endsWith('/test-triggers'))
        return {
          data: {
            data: [
              {
                id: 'tr1',
                responseKey: 'channel.follow',
                userDisplayName: 'sample_viewer',
                variables: { user: 'sample_viewer' },
              },
              {
                id: 'tr2',
                responseKey: 'timer.fired',
                userDisplayName: null,
                variables: { 'timer.name': 'Hydrate' },
              },
            ],
          },
          response: { status: 200, ok: true },
        };

      if (path.endsWith('/project'))
        return {
          data: {
            data: {
              files: { 'index.ts': 'NomNomz.chat.send("hi")' },
              manifest: {
                entry: 'index.ts',
                kind: 'script',
                framework: 'none',
              },
            },
          },
          response: { status: 200, ok: true },
        };

      if (path.endsWith('/blast-radius'))
        return { data: { data: blast }, response: { status: 200, ok: true } };

      if (path.endsWith('/versions'))
        return { data: { data: versions, hasMore: false }, response: { status: 200, ok: true } };

      if (path.endsWith('/code-scripts/{id}')) {
        const row = scripts.find((one) => one.id === id);

        return { data: { data: { ...row, ...detailExtra } }, response: { status: 200, ok: true } };
      }

      return { data: { data: scripts }, response: { status: 200, ok: true } };
    },
    POST: async (path: string, options?: Options): Promise<Answer> => {
      const id = String(options?.params?.path?.id ?? '');

      calls.push({
        method: 'POST',
        path,
        body: options?.body,
        id,
      });

      if (path.endsWith('/test-run')) {
        if (testLimited)
          return {
            error: { message: 'Too many tests' },
            response: {
              status: 429,
              ok: false,
              headers: new Headers({ 'Retry-After': '30' }),
            },
          };

        return {
          data: { data: testResult },
          response: {
            status: 200,
            ok: true,
            headers: new Headers(),
          },
        };
      }

      if (createRefusal !== null && path.endsWith('/code-scripts'))
        return { error: createRefusal, response: { status: 403, ok: false } };

      return { data: { data: { id: 'new1' } }, response: { status: 200, ok: true } };
    },
    PUT: async (path: string, options?: Options): Promise<Answer> => {
      const id = String(options?.params?.path?.id);

      calls.push({
        method: 'PUT',
        path,
        body: options?.body,
        id,
      });

      if (projectRefused && path.endsWith('/project'))
        return {
          error: { message: 'Cannot find module ./util.' },
          response: { status: 400, ok: false },
        };

      return { data: { data: { rebuilt: [] } }, response: { status: 200, ok: true } };
    },
    DELETE: async (path: string, options?: Options): Promise<Answer> => {
      const id = String(options?.params?.path?.id);

      calls.push({
        method: 'DELETE',
        path,
        body: undefined,
        id,
      });

      scripts = scripts.filter((row) => row.id !== id);

      return { data: { data: null }, response: { status: 200, ok: true } };
    },
    PATCH: async (path: string, options?: Options): Promise<Answer> => {
      const id = String(options?.params?.path?.id);

      calls.push({
        method: 'PATCH',
        path,
        body: options?.body,
        id,
      });

      const body = options?.body as Record<string, unknown>;

      scripts = scripts.map((row) =>
        row.id === id
          ? { ...row, ...body }
          : row);

      return { data: { data: null }, response: { status: 200, ok: true } };
    },
  },
}));

const access = vi.hoisted(() => ({ author: true }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean =>
      (key === 'code:script:author' && access.author) || key === 'billing:read',
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

// Monaco needs a real browser (the e2e code-editor specs prove the window); here it only shows what it was given.
vi.mock('@/components/code-editor/CodeEditorWindow.vue', async () => {
  const { defineComponent: define, h: render } = await import('vue');

  return {
    default: define({
      props: ['files', 'entry', 'testRun'],
      setup: (props: {
        files: Record<string, string>;
        entry: string;
        testRun?: unknown;
      }) => () =>
        render('div', {
          role: 'dialog',
          'aria-modal': 'true',
          'data-code-editor-window': '',
          'data-files': Object.keys(props.files).join(','),
          'data-entry': props.entry,
          'data-test-run': String(props.testRun !== undefined),
        }),
    }),
  };
});

let mounted: VueWrapper | null = null;
let pinia: Pinia;
let router: Router;

beforeEach(() => {
  localStorage.clear();
  calls.length = 0;
  access.author = true;
  refused = false;
  scriptTime = 1_800_000;
  createRefusal = null;
  projectRefused = false;
  versions = [];
  testResult = WORKED;
  testLimited = false;

  blast = {
    categories: [
      {
        categoryKey: 'dashboard.scripts.blast.pipelines',
        count: 2,
        sample: ['Raid flow', 'Hype'],
      },
      {
        categoryKey: 'dashboard.scripts.blast.timers',
        count: 1,
        sample: ['Hourly'],
      },
    ],
    isMinimum: false,
    totalReferences: 3,
  };

  detailExtra = {
    language: 'typescript',
    currentVersionId: 'v1',
    currentVersion: {
      version: 3,
      declaredCapabilities: ['chat.send', 'variables.write'],
    },
  };

  scripts = fixtures();
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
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

async function open(
  url: string = '/app/scripts',
  history: RouterHistory = createMemoryHistory(),
  before?: string,
): Promise<void> {
  const blank = { template: '<div />' };

  router = createRouter({
    history,
    routes: [
      {
        path: '/app/scripts',
        name: 'dashboard-scripts',
        component: blank,
      },
      {
        path: '/app/pipelines/:id',
        name: 'dashboard-pipeline',
        component: blank,
      },
      { path: '/home', component: blank },
    ],
  });

  if (before) {
    await router.push(before);
  }

  await router.push(url);

  mounted = mount(ScriptsView, {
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
const rows = (): HTMLElement[] => [
  ...document.body.querySelectorAll<HTMLElement>('[data-script-row]'),
];
const rowNames = (): string[] =>
  rows().map((row) => row.querySelector('span.font-medium')?.textContent?.trim() ?? '');
const tabCount = (label: string): string =>
  (
    [...document.body.querySelectorAll<HTMLElement>('[role="tab"]')].find((t) =>
      t.textContent?.trim().startsWith(label),
    )?.textContent ?? ''
  )
    .replace(label, '')
    .trim();
const byText = (selector: string, label: string): HTMLElement | undefined =>
  [...document.body.querySelectorAll<HTMLElement>(selector)].find(
    (node) => node.textContent?.trim() === label,
  );

const typeSearch = async (value: string): Promise<void> => {
  const input = document.body.querySelector('input[type="search"]') as HTMLInputElement;

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
};

// Stoney 2026-11-03: "a close is a history pop". The real router on the real history.
describe('ScriptsView history', () => {
  const page = '/app/scripts';
  const backLink = (): HTMLElement =>
    document.body.querySelector<HTMLElement>('[data-detail-back]')!;

  beforeEach(() => {
    window.history.replaceState(null, '', '/');
  });

  it('opens a script with one step and closes it by popping, then Back leaves the page', async () => {
    await open(page, createWebHistory(), '/home');
    const start = position();

    rows()[0]!.querySelector<HTMLElement>('[aria-pressed]')!.click();
    await settle();
    expect(position()).toBe(start + 1);
    expect(router.currentRoute.value.query.script).toBeTypeOf('string');
    expect(backLink()).not.toBeNull();

    backLink().click();
    await settle();
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);
    expect(document.body.querySelector('[data-slot="script-detail"]')).toBeNull();

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });

  it('closes a pasted link by replacing, so Back leaves the page', async () => {
    await open(`${page}?script=s1`, createWebHistory(), '/home');
    const start = position();

    backLink().click();
    await settle();
    expect(position()).toBe(start);
    expect(router.currentRoute.value.fullPath).toBe(page);

    await pressBack();
    expect(router.currentRoute.value.fullPath).toBe('/home');
  });
});

describe('ScriptsView', () => {
  it('counts each tab from the list, with Failed as the rows that have a runtime error', async () => {
    await open();

    expect(tabCount('All')).toBe('4');
    expect(tabCount('On')).toBe('2');
    expect(tabCount('Off')).toBe('2');
    expect(tabCount('Failed')).toBe('1');

    expect(rowNames()).toEqual([
      'Hype Train Banner',
      'Raid Welcome',
      'Quote Keeper',
      'Clip Poster',
    ]);

    await router.push('/app/scripts?view=failed');
    await settle();
    expect(rowNames()).toEqual(['Raid Welcome']);

    await router.push('/app/scripts?view=off');
    await settle();
    expect(rowNames()).toEqual(['Quote Keeper', 'Clip Poster']);
  });

  // Owner 2026-12-06, the Scripts list with no sort: "where is my sorter?"
  it('sorts the list by last edit, by name and by last run, and flips the order', async () => {
    await open();

    const sort = document.body.querySelector<HTMLElement>('[data-list-sort]')!;
    const choose = (label: string): void =>
      [...sort.querySelectorAll<HTMLElement>('button')].find((button) => button.textContent?.trim() === label)!.click();

    expect(rowNames()).toEqual(['Hype Train Banner', 'Raid Welcome', 'Quote Keeper', 'Clip Poster']);

    choose('A to Z');
    await settle();
    expect(rowNames()).toEqual(['Clip Poster', 'Hype Train Banner', 'Quote Keeper', 'Raid Welcome']);

    sort.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
    await settle();
    expect(rowNames()).toEqual(['Raid Welcome', 'Quote Keeper', 'Hype Train Banner', 'Clip Poster']);

    // The most recent run first; a script that never ran goes last.
    choose('Last run');
    await settle();
    expect(rowNames()).toEqual(['Raid Welcome', 'Clip Poster', 'Hype Train Banner', 'Quote Keeper']);
  });

  it('filters the list by the name or description typed in the search box', async () => {
    await open();

    await typeSearch('raid');
    expect(rowNames()).toEqual(['Raid Welcome']);

    await typeSearch('new clips');
    expect(rowNames()).toEqual(['Clip Poster']);

    await typeSearch('zzz');
    expect(rowNames()).toEqual([]);
    expect(text()).toContain('No script matches "zzz".');
    expect(document.body.querySelector('[data-empty-kind="noMatch"]')).not.toBeNull();
  });

  it('switches a script off with a PATCH of isEnabled only and moves the tab counts', async () => {
    await open('/app/scripts?view=on');
    const toggle = rows()[0]!.querySelector('button[role="switch"]') as HTMLButtonElement;

    expect(toggle.getAttribute('aria-checked')).toBe('true');

    toggle.click();
    await settle();

    const patches = calls.filter((call) => call.method === 'PATCH');

    expect(patches).toHaveLength(1);
    expect(patches[0]!.path).toContain('/code-scripts/{id}/enabled');
    expect(patches[0]!.id).toBe('s1');
    expect(patches[0]!.body).toEqual({ isEnabled: false });
    expect(tabCount('On')).toBe('1');
    expect(tabCount('Off')).toBe('3');
    expect(rowNames()).toEqual(['Raid Welcome']);
  });

  it('says in one line whether the last run worked or failed, or that there was none', async () => {
    await open();

    expect(rows()[2]!.textContent).toContain('Never run');
    expect(rows()[0]!.textContent).toMatch(/Worked (?:last|.+ ago)/);
    expect(rows()[0]!.textContent).not.toContain('Never run');
    expect(rows()[1]!.textContent).toContain('Failed');
  });

  it('shows the bot reason, not the empty text, when the bot refuses the list', async () => {
    refused = true;
    await open();

    expect(text()).toContain(REFUSAL);
    expect(text()).not.toContain('This channel has no scripts yet.');
    expect(rowNames()).toEqual([]);
  });

  it('opens Delete with the blast counts, sends no DELETE before confirm and one after', async () => {
    await open('/app/scripts?script=s1');
    expect(calls.filter((call) => call.method === 'DELETE')).toHaveLength(0);

    byText('button', 'Delete')!.click();
    await settle();

    const dialog: string = document.body.querySelector('[role="alertdialog"]')?.textContent ?? '';

    expect(dialog).toContain('2 pipelines');
    expect(dialog).toContain('1 timers');

    expect(calls.filter((call) => call.method === 'DELETE')).toHaveLength(0);

    (document.body.querySelector('[data-confirm-action]') as HTMLElement).click();
    await settle();

    const deletes = calls.filter((call) => call.method === 'DELETE');

    expect(deletes).toHaveLength(1);
    expect(deletes[0]!.id).toBe('s1');
    expect(rowNames()).not.toContain('Hype Train Banner');
  });

  it('says at least when the blast count is only a minimum', async () => {
    blast = { ...blast, isMinimum: true };
    await open('/app/scripts?script=s1');

    byText('button', 'Delete')!.click();
    await settle();

    const dialog: string = document.body.querySelector('[role="alertdialog"]')?.textContent ?? '';

    expect(dialog).toContain('At least 2 pipelines');
    expect(dialog).toContain('At least 1 timers');
  });

  it('creates a script with name, description and starter code, then opens it', async () => {
    await open();

    byText('button', 'New script')!.click();
    await settle();
    const input = document.body.querySelector('[role="dialog"] input') as HTMLInputElement;

    input.value = 'Dice';
    input.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
    byText('button', 'Create script')!.click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);
    const body = posts[0]!.body as Record<string, unknown>;

    expect(body.name).toBe('Dice');
    expect(body.description).toBe('');
    expect(String(body.sourceCode)).toContain('NomNomz.random.int');
    expect(body.kind).toBe('script');
    expect(router.currentRoute.value.query.script).toBe('new1');
  });

  it('creates a library with a function that is ready to import', async () => {
    await open();

    byText('button', 'New script')!.click();
    await settle();
    byText('[role="dialog"] button', 'Library')!.click();
    await settle();
    const input = document.body.querySelector('[role="dialog"] input') as HTMLInputElement;

    input.value = 'Greetings';
    input.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
    byText('button', 'Create library')!.click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts.map((post) => post.body)).toEqual([expect.objectContaining({
      name: 'Greetings',
      kind: 'library',
      sourceCode: expect.stringContaining('export function greet'),
    })]);
  });

  it('shows how to import a library and what uses it, with no switch and no test', async () => {
    scripts = [script('lib1', 'My Greetings!', { kind: 'library', isEnabled: false })];

    blast = {
      categories: [
        {
          categoryKey: 'blast_radius_category_widgets',
          count: 1,
          sample: ['Banner'],
        },
        {
          categoryKey: 'blast_radius_category_code_scripts',
          count: 1,
          sample: ['Welcome'],
        },
      ],
      isMinimum: false,
      totalReferences: 2,
    };

    await open('/app/scripts?script=lib1');

    expect(document.body.querySelector('[data-script-row]')?.textContent).toContain('Library, @lib/my-greetings');
    expect(document.body.querySelector('[data-slot="library-import"] code')?.textContent).toBe('import { … } from \'@lib/my-greetings\';');
    expect(document.body.querySelector('[data-slot="script-used-by"]')?.textContent).toContain('1 widgets: Banner');
    expect(document.body.querySelector('[data-slot="script-used-by"]')?.textContent).toContain('1 scripts: Welcome');
    expect(document.body.querySelector('[role="switch"]')).toBeNull();
    expect(byText('button', 'Run test')).toBeFalsy();
    expect(tabCount('Off')).toBe('0');
  });

  it('duplicates the whole project and its values, but no secret value', async () => {
    const warned = vi.spyOn(toast, 'success');

    detailExtra = {
      ...detailExtra,
      currentVersion: { version: 2, declaredCapabilities: [] },
      settingsValues: {
        greeting: 'Hi',
        apiToken: 'abc',
        feeds: [{ name: 'a', secretKey: 'x' }],
      },
    };

    await open('/app/scripts?script=s1');
    byText('button', 'Duplicate')!.click();
    await settle();

    const writes = calls.filter((call) => call.method === 'POST' || call.method === 'PUT');

    expect(writes.map((call) => [call.method, call.id])).toEqual([
      ['POST', ''],
      ['PUT', 'new1'],
      ['PUT', 'new1'],
    ]);

    expect(writes[0]!.body).toMatchObject({ name: expect.stringMatching(/ copy$/) });

    expect(writes[1]!.body).toMatchObject({
      files: { 'index.ts': 'NomNomz.chat.send("hi")' },
      manifest: { entry: 'index.ts' },
    });

    expect(writes[2]!.body).toEqual({ values: { greeting: 'Hi', feeds: [{ name: 'a' }] } });

    expect(warned).toHaveBeenCalledWith(
      'The copy leaves these secret settings empty: apiToken, secretKey. Type them in on the copy.',
    );

    expect(router.currentRoute.value.query.script).toBe('new1');
  });

  it('removes a half made copy and says why when its code is refused', async () => {
    projectRefused = true;
    detailExtra = { ...detailExtra, currentVersion: { version: 2, declaredCapabilities: [] } };

    await open('/app/scripts?script=s1');
    byText('button', 'Duplicate')!.click();
    await settle();

    expect(calls.filter((call) => call.method === 'DELETE').map((call) => call.id)).toEqual(['new1']);
    expect(document.body.textContent).toContain('Cannot find module ./util.');
    expect(router.currentRoute.value.query.script).toBe('s1');
  });

  it('shows the errors of the newest code when the bot refused it', async () => {
    versions = [{
      id: 'v2',
      version: 2,
      validationStatus: 'rejected',
      validationErrors: [{ message: 'Cannot find name nope.', line: 4 }],
    }];

    await open('/app/scripts?script=s1');

    expect(document.body.querySelector('[data-slot="script-problems"]')?.textContent).toContain(
      'Line 4: Cannot find name nope.',
    );
  });

  it('names each power in plain words and keeps a power it has no words for readable', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 3,
        declaredCapabilities: ['chat.send', 'user.get', 'variables.write'],
      },
    };

    await open('/app/scripts?script=s1');

    const powers = document.body.querySelector('[data-slot="script-powers"]') as HTMLElement;
    const items = [...powers.querySelectorAll('li')].map((li) => li.textContent?.trim());

    expect(items).toEqual(['Send chat messages', 'Read a user profile', 'Variables write']);
    expect(powers.textContent).not.toContain('chat.send');
    expect(powers.querySelectorAll('button, input, [role="switch"]')).toHaveLength(0);
    expect(document.body.textContent).toContain('Typescript');
  });

  it('says what uses the script from its blast read, and what to do when nothing does', async () => {
    await open('/app/scripts?script=s1');

    const usedBy = document.body.querySelector('[data-slot="script-used-by"]') as HTMLElement;

    expect(usedBy.textContent).toContain('2 pipelines: Raid flow, Hype');
    expect(usedBy.textContent).toContain('1 timers: Hourly');

    blast = {
      categories: [],
      isMinimum: false,
      totalReferences: 0,
    };

    await router.push('/app/scripts?script=s2');
    await settle();

    expect(document.body.querySelector('[data-slot="script-used-by"]')?.textContent).toContain(
      'Nothing runs this script yet.',
    );
  });

  it('leaves the own saved versions out of what runs the script, and names a kind with no samples', async () => {
    blast = {
      categories: [
        {
          categoryKey: 'blast_radius_category_code_script_versions',
          count: 5,
          sample: [],
        },
        {
          categoryKey: 'blast_radius_category_pipeline_steps',
          count: 2,
          sample: [],
        },
      ],
      isMinimum: false,
      totalReferences: 7,
    };

    await open('/app/scripts?script=s1');

    const usedBy = document.body.querySelector('[data-slot="script-used-by"]') as HTMLElement;

    expect([...usedBy.querySelectorAll('li')].map((li) => li.textContent?.trim())).toEqual([
      '2 pipeline steps',
    ]);

    expect(usedBy.textContent).not.toContain('blast_radius');
  });

  it('shows no settings section while the script declares no settings', async () => {
    await open('/app/scripts?script=s1');

    expect(text()).not.toContain('No settings available yet.');
    expect(text()).not.toContain('Settings');
  });

  it('opens the code in the editor, not in a locked block', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 3,
        declaredCapabilities: [],
        sourceCode: 'NomNomz.chat.send("hi")',
        validationStatus: 'Valid',
        validationErrors: [],
      },
    };

    await open('/app/scripts?script=s1');

    expect(document.body.querySelector('pre')).toBeNull();
    expect(document.body.querySelector('[data-code-editor-window]')).toBeNull();

    byText('a', 'Edit code')!.click();
    await settle();

    expect(
      calls.some(
        (call) => call.path === '/api/v{version}/code-scripts/{id}/project' && call.id === 's1',
      ),
    ).toBe(true);

    const editor = document.body.querySelector<HTMLElement>('[data-code-editor-window]');

    expect(editor?.dataset).toMatchObject({
      files: 'index.ts',
      entry: 'index.ts',
      testRun: 'true',
    });
  });

  it('shows the line of a validation error in the detail, without a code block', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 3,
        declaredCapabilities: [],
        sourceCode: 'NomNomz.chat.send("hi")\nbroken(',
        validationStatus: 'Invalid',
        validationErrors: [{
          code: 'syntax',
          message: 'Unexpected end',
          line: 2,
          column: 8,
        }],
      },
    };

    await open('/app/scripts?script=s1');

    const problems = document.body.querySelector('[data-slot="script-problems"]') as HTMLElement;

    expect(problems.textContent).toContain('Line 2: Unexpected end');
    expect(document.body.querySelector('textarea, pre')).toBeNull();
  });

  it('Run test posts to the test-run path of the script and shows the result with its duration', async () => {
    await open('/app/scripts?script=s1');

    byText('button', 'Run test')!.click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);
    expect(posts[0]!.path).toBe('/api/v{version}/code-scripts/{id}/test-run');
    expect(posts[0]!.id).toBe('s1');

    expect(posts[0]!.body).toEqual({
      variables: {},
      args: [],
      trigger: null,
    });

    const result: string =
      document.body.querySelector('[data-slot="script-test-result"]')?.textContent ?? '';

    expect(result).toContain('Worked');
    expect(result).toContain('42 ms');
    expect(document.body.querySelector('[role="dialog"]')).toBeNull();
  });

  it('stacks the trigger and the timeline as two full-width sections with a divider, and keeps the label readable', async () => {
    // The event picker, and its label, show only for a script that reads what starts it.
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 1,
        declaredCapabilities: [],
        sourceCode: 'bot.getVar(\'user\')',
        validationStatus: 'Valid',
        validationErrors: [],
      },
    };

    await open('/app/scripts?script=s1');
    byText('button', 'Run test')!.click();
    await settle();

    const trigger = document.body.querySelector('[data-slot="script-test-trigger"]');
    const timeline = document.body.querySelector('[data-slot="script-test-timeline-section"]');

    expect(trigger?.className).not.toContain('6rem');
    expect(timeline?.className).not.toContain('6rem');
    expect(trigger?.firstElementChild?.tagName).toBe('H3');
    expect(timeline?.firstElementChild?.tagName).toBe('H3');
    expect(trigger?.className).toContain('border-b');
    expect(timeline?.className).toContain('border-t');
    expect(document.body.querySelector('label[for="script-test-event"]')?.className).toContain('leading-snug');
  });

  it('lays the test panel out as a trigger section and a result section with the run timeline as numbered rows', async () => {
    await open('/app/scripts?script=s1');

    const trigger = document.body.querySelector('[data-slot="script-test-trigger"]');

    expect(trigger?.querySelector('button')?.textContent).toContain('Run test');

    byText('button', 'Run test')!.click();
    await settle();

    const result = document.body.querySelector('[data-slot="script-test-result"]');
    const rows = [...(result?.querySelectorAll('[data-slot="script-test-timeline"] > li') ?? [])];

    expect(result?.querySelector('h3')?.textContent).toBe('Timeline');
    expect(rows).toHaveLength(1);
    expect(rows[0]?.querySelectorAll('span').length).toBe(3);
    expect(rows[0]?.textContent).toContain('1');
    expect(rows[0]?.textContent).toContain('Started: chat message');
    expect(result?.textContent).toContain('hello');
    expect(trigger?.contains(result ?? null)).toBe(false);
  });

  it('names the trigger section, and shows an effect step in plain words instead of its internal key', async () => {
    testResult = {
      ...WORKED,
      timeline: [
        {
          seq: 1,
          kind: 'start',
          text: 'Started: chat message',
        },
        {
          seq: 2,
          kind: 'effect',
          text: 'tts.speak: someone just air-hugged',
        },
        {
          seq: 3,
          kind: 'effect',
          text: 'mystery.thing: x',
        },
      ],
    };

    await open('/app/scripts?script=s1');

    const trigger = document.body.querySelector('[data-slot="script-test-trigger"]');

    expect(trigger?.querySelector('h3')?.textContent).toBe('Trigger');

    byText('button', 'Run test')!.click();
    await settle();

    const rows = [
      ...document.body.querySelectorAll('[data-slot="script-test-timeline"] > li'),
    ].map((row) => row.textContent);

    expect(rows[1]).toContain('Speak with text to speech');
    expect(rows[1]).toContain('someone just air-hugged');
    expect(rows[1]).not.toContain('tts.speak');
    expect(rows[2]).toContain('Mystery thing');
    expect(rows[2]).not.toContain('mystery.thing');
  });

  it('keeps the session runs out of sight until a test has run', async () => {
    await open('/app/scripts?script=s1');

    expect(byText('button', 'Runs')).toBeUndefined();

    byText('button', 'Run test')!.click();
    await settle();

    expect(byText('button', 'Runs')).not.toBeUndefined();
  });

  it('says what the script reads from what starts it, taken from its code', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 1,
        declaredCapabilities: [],
        sourceCode: 'const who = bot.getVar(\'user\'); const w = bot.args[0];',
        validationStatus: 'Valid',
        validationErrors: [],
      },
    };

    await open('/app/scripts?script=s1');

    const reads = document.body.querySelector('[data-slot="script-reads"]');

    expect(reads?.textContent).toContain('The words typed after the command');
    expect(reads?.textContent).toContain('The viewer who started it');
  });

  it('shows no reads section for a script that asks its trigger for nothing', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 1,
        declaredCapabilities: [],
        sourceCode: 'NomNomz.random.int(1, 6);',
        validationStatus: 'Valid',
        validationErrors: [],
      },
    };

    await open('/app/scripts?script=s1');

    expect(document.body.querySelector('[data-slot="script-reads"]')).toBeNull();
  });

  it('offers only the events the script can read from, and none when it reads nothing', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 1,
        declaredCapabilities: [],
        sourceCode: 'bot.getVar(\'user\')',
        validationStatus: 'Valid',
        validationErrors: [],
      },
    };

    await open('/app/scripts?script=s1');

    const options = mounted!.findComponent(OptionSelect).props('options').map((option) => option.label);

    expect(options).toEqual(['No event', 'channel.follow (sample_viewer)']);
  });

  it('offers the sample events in one choice, not as a row each, and tests with the one picked', async () => {
    detailExtra = {
      ...detailExtra,
      currentVersion: {
        version: 1,
        declaredCapabilities: [],
        sourceCode: 'bot.getVar(\'user\')',
        validationStatus: 'Valid',
        validationErrors: [],
      },
    };

    await open('/app/scripts?script=s1');

    expect(document.body.querySelector('[data-slot="script-samples"]')).toBeNull();
    expect(byText('button', 'Test')).toBeUndefined();

    mounted!.findComponent(OptionSelect).vm.$emit('update:modelValue', 'tr1');
    await settle();

    byText('button', 'Run test')!.click();
    await settle();

    const posts = calls.filter((call) => call.method === 'POST');

    expect(posts).toHaveLength(1);

    expect(posts[0]!.body).toEqual({
      variables: { user: 'sample_viewer' },
      args: [],
      trigger: 'tr1',
    });
  });

  it('a failed result opens the dialog with the error, the line and column and the steps', async () => {
    testResult = BROKE;
    await open('/app/scripts?script=s2');

    byText('button', 'Run test')!.click();
    await settle();

    const dialog: string = document.body.querySelector('[role="dialog"]')?.textContent ?? '';

    expect(dialog).toContain('The run failed');
    expect(dialog).toContain('ReferenceError: raider is not defined');
    expect(dialog).toContain('index.ts line 4, column 42');
    expect(dialog).toContain('Stopped with an error');
    expect(dialog).toContain('chat.send');
  });

  it('lists session runs newest first and the Failed filter hides the one that worked', async () => {
    await open('/app/scripts?script=s1');
    byText('button', 'Run test')!.click();
    await settle();

    testResult = BROKE;
    await router.push('/app/scripts?script=s2');
    await settle();
    byText('button', 'Run test')!.click();

    await settle();

    (document.body.querySelector('[data-close]') as HTMLElement).click();
    await settle();

    // Below laptop width the runs are a drawer that the Runs button opens.
    byText('button', 'Runs')!.click();
    await settle();

    expect(document.body.querySelector('[role="dialog"][data-slot="list-detail-aside"]')).not.toBeNull();

    const runNames = (): string[] =>
      [...document.body.querySelectorAll<HTMLElement>('[data-run-row] [data-run-name]')].map(
        (node) => node.textContent?.trim() ?? '',
      );

    expect(runNames()).toEqual(['Raid Welcome', 'Hype Train Banner']);

    byText('[data-slot="toggle-group-item"]', 'Failed')!.click();
    await settle();
    expect(runNames()).toEqual(['Raid Welcome']);
  });

  it('keeps the run filter after the runs panel is opened again', async () => {
    const run = (id: number, name: string, success: boolean) => ({
      id,
      scriptId: `s${id}`,
      scriptName: name,
      at: new Date(2026, 9, 13, 12, id),
      trigger: null,
      result: { ...(WORKED as object), success } as SessionRun['result'],
    }) as const satisfies SessionRun;
    const runs: SessionRun[] = [run(1, 'Raid Welcome', true), run(2, 'Hype Train Banner', false)];
    const names = (): string[] =>
      [...document.body.querySelectorAll<HTMLElement>('[data-run-row] [data-run-name]')].map(
        (node) => node.textContent?.trim() ?? '',
      );
    const panel = (): VueWrapper =>
      mount(ScriptRunsPanel, {
        attachTo: document.body,
        props: { runs },
        global: { plugins: [i18n] },
      });

    const first = panel();

    byText('[data-slot="toggle-group-item"]', 'Failed')!.click();
    await settle();
    expect(names()).toEqual(['Hype Train Banner']);
    first.unmount();
    document.body.innerHTML = '';

    const second = panel();

    await settle();
    expect(names()).toEqual(['Hype Train Banner']);
    second.unmount();
  });

  it('a 429 disables Run test and says to wait', async () => {
    testLimited = true;
    await open('/app/scripts?script=s1');

    byText('button', 'Run test')!.click();
    await settle();

    expect((byText('button', 'Run test') as HTMLButtonElement).disabled).toBe(true);
    expect(text()).toContain('Too many tests, wait a moment');
    expect(document.body.querySelector('[data-run-row]')).toBeNull();
  });

  it('gives the phone a labeled back button that returns to the list', async () => {
    await open('/app/scripts?script=s1');

    const back = document.body.querySelector<HTMLElement>('[data-detail-back]');

    expect(mounted!.findComponent(DetailEditorPane).props('open')).toBe(true);
    expect(back?.textContent?.trim()).toBe('Back to the list');
    expect(back?.className).toContain('md:hidden');

    back!.click();
    await settle();

    expect(router.currentRoute.value.query.script).toBeUndefined();
  });

  it('offers a way back to the pipeline that sent the person here, and keeps it while a script is open', async () => {
    await open('/app/scripts?script=s1&back=/app/pipelines/p1%3Fstep%3Dhi');

    const back = document.body.querySelector<HTMLElement>('[data-slot="back-link"]');

    expect(back?.textContent?.trim()).toBe('Back to the pipeline');

    back!.click();
    await settle();

    expect(router.currentRoute.value.fullPath).toBe('/app/pipelines/p1?step=hi');
  });

  it.each([
    'https://evil.example/app/x',
    '//evil.example/app/x',
    '/login',
    '/app/nowhere',
  ])('ignores the back target %s that leaves the dashboard', async (bad: string) => {
    await open(`/app/scripts?script=s1&back=${encodeURIComponent(bad)}`);

    expect(document.body.querySelector('[data-slot="back-link"]:not([data-detail-back])')).toBeNull();
  });

  it('sets Delete apart from Run test in its own footer, below the content', async () => {
    await open('/app/scripts?script=s1');

    const header = document.body.querySelector<HTMLElement>('[data-slot="detail-pane-header"]')!;
    const footer = document.body.querySelector<HTMLElement>('[data-slot="script-footer"]')!;

    expect(header.textContent).toContain('Edit code');
    expect(header.textContent).not.toContain('Delete');
    expect(footer.querySelector('[data-editor-delete]')?.getAttribute('data-variant')).toBe('ghost');
    expect(footer.className).not.toContain('border-t');
  });

  it('locks the detail with the reason without code:script:author, and unlocks it with it', async () => {
    access.author = false;
    await open('/app/scripts?script=s1');

    const locked = document.body
      .querySelector('[data-slot="script-detail"]')!
      .closest('[data-slot="read-only-scope"]')!;

    expect(locked.hasAttribute('disabled')).toBe(true);
    expect(locked.getAttribute('title')).toBe(en.dashboard.scripts.detail.readOnly);

    mounted?.unmount();
    mounted = null;
    access.author = true;
    await open('/app/scripts?script=s1');

    const unlocked = document.body
      .querySelector('[data-slot="script-detail"]')!
      .closest('[data-slot="read-only-scope"]')!;

    expect(unlocked.hasAttribute('disabled')).toBe(false);
  });

  it('gives the page one primary action, Edit code, and keeps Run test quiet', async () => {
    await open('/app/scripts?script=s1');

    expect(byText('a', 'Edit code')!.getAttribute('data-variant') ?? 'default').toBe('default');
    expect(byText('button', 'Run test')!.getAttribute('data-variant')).toBe('outline');
  });

  it('never lets the detail cards shrink into each other', async () => {
    await open('/app/scripts?script=s1');

    const cards = [
      ...document.body.querySelectorAll<HTMLElement>(
        '[data-slot="script-detail"] :is([data-slot="panel-card"], [data-slot="script-test"])',
      ),
    ];

    expect(cards.length).toBeGreaterThanOrEqual(2);
    expect(cards.every((card) => card.className.includes('shrink-0'))).toBe(true);
  });

  it('says so when the channel has no scripts', async () => {
    scripts = [];
    await open();

    expect(text()).toContain('This channel has no scripts yet.');
  });
});

const planNotice = (): HTMLElement | null =>
  document.body.querySelector<HTMLElement>('[data-plan-notice]');
const button = (label: string): HTMLButtonElement =>
  byText('button', label) as HTMLButtonElement;
const detailSwitch = (): HTMLButtonElement =>
  document.body.querySelector<HTMLButtonElement>('[data-slot="script-detail"] button[role="switch"]')!;
const rowSwitch = (name: string): HTMLButtonElement =>
  rows()
    .find((row) => row.textContent?.includes(name))!
    .querySelector<HTMLButtonElement>('button[role="switch"]')!;

describe('ScriptsView on a plan without code scripts', () => {
  beforeEach(() => {
    scriptTime = 0;
  });

  it('shows one plain notice, and no notice when the plan has script time', async () => {
    await open();

    expect(planNotice()?.textContent?.trim()).toBe(PLAN_NOTICE);
    expect(text().split(PLAN_NOTICE)).toHaveLength(2);

    mounted?.unmount();
    mounted = null;
    scriptTime = 1_800_000;
    await open();

    expect(planNotice()).toBeNull();
    expect(text()).not.toContain(PLAN_NOTICE);
  });

  it('keeps no notice for a plan with no limit on script time', async () => {
    scriptTime = -1;
    await open();

    expect(planNotice()).toBeNull();
    expect(button('New script').disabled).toBe(false);
  });

  it('disables New script and sends nothing when it is pressed', async () => {
    await open();

    expect(button('New script').disabled).toBe(true);

    button('New script').click();
    await settle();

    expect(document.body.querySelector('[role="dialog"]')).toBeNull();
    expect(calls.filter((call) => call.method === 'POST')).toHaveLength(0);
  });

  it('disables Edit code and Duplicate with the reason, and leaves Delete usable', async () => {
    await open('/app/scripts?script=s1');

    expect(button('Edit code').disabled).toBe(true);
    expect(button('Edit code').closest('[title]')?.getAttribute('title')).toBe(PLAN_NOTICE);
    expect(button('Duplicate').disabled).toBe(true);
    expect(button('Delete').disabled).toBe(false);
  });

  it('refuses to switch a script on, in the list and in the detail, but lets one switch off', async () => {
    await open('/app/scripts?script=s3');

    expect(rowSwitch('Quote Keeper').disabled).toBe(true);
    expect(detailSwitch().disabled).toBe(true);
    expect(rowSwitch('Hype Train Banner').disabled).toBe(false);

    detailSwitch().click();
    await settle();

    expect(calls.filter((call) => call.method === 'PATCH')).toHaveLength(0);

    mounted?.unmount();
    mounted = null;
    await open('/app/scripts?script=s1');

    expect(detailSwitch().disabled).toBe(false);
  });

  it('leaves every control on when the plan has script time', async () => {
    scriptTime = 1_800_000;
    await open('/app/scripts?script=s3');

    expect(button('New script').disabled).toBe(false);
    expect(byText('a', 'Edit code')?.getAttribute('href')).toBe('/app/scripts?script=s3&code=open');
    expect(button('Duplicate').disabled).toBe(false);
    expect(detailSwitch().disabled).toBe(false);
    expect(rowSwitch('Quote Keeper').disabled).toBe(false);
  });

  it('shows the server text alone when a refused create reaches the dialog', async () => {
    scriptTime = 1_800_000;

    createRefusal = {
      status: 'error',
      message: PLAN_NOTICE,
      code: 'PLAN_REQUIRED',
    };

    await open();
    button('New script').click();
    await settle();

    const input = document.body.querySelector('[role="dialog"] input') as HTMLInputElement;

    input.value = 'Dice';
    input.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
    button('Create script').click();
    await settle();

    const dialog = document.body.querySelector('[role="dialog"]')?.textContent ?? '';

    expect(dialog).toContain(PLAN_NOTICE);
    expect(dialog).not.toContain('PLAN_REQUIRED');
    expect(dialog).not.toContain('You do not have the right');
  });
});
