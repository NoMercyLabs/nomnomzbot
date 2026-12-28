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

import { queryClient } from '@/api/queryClient';
import { i18n } from '@/i18n';
import { useSaveErrorsStore } from '@/stores/saveErrors';

import en from '../i18n/en.json';
import StreamView from '../StreamView.vue';

type Options = {
  params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
  body?: unknown;
};
type Call = {
  method: string;
  path: string;
  body: unknown;
  query: unknown;
  pathParams: unknown;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];
let answers: Record<string, () => Answer> = {};
let saveRefused = false;

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });
const refused = (): Answer => ({
  error: { status: 'error' },
  response: { status: 403, ok: false },
});

const streamInfo = {
  title: 'Building the bot',
  gameName: 'Software and Game Development',
  tags: ['coding', 'English'],
  isLive: false,
  viewerCount: 0,
  startedAt: null,
  language: 'en',
  lastStreamedAt: '2026-10-10T20:00:00Z',
  contentLabels: ['Gambling', 'MatureGame'],
  isBrandedContent: false,
};

const pastStream = (id: string, title: string, game: string) => ({
  streamId: id,
  title,
  gameName: game,
  startedAt: '2026-10-10T18:00:00Z',
  endedAt: '2026-10-10T20:30:00Z',
  durationSeconds: 9000,
  peakViewers: 31,
}) as const satisfies Record<string, unknown>;

function freshAnswers() {
  return {
    '/stream': () => ok({ ...streamInfo }),
    '/analytics/streams': () =>
      ok([
        pastStream('s1', 'Fixing the queue', 'Just Chatting'),
        pastStream('s2', 'Building the bot', 'Software and Game Development'),
      ]),
    '/stream/categories': () =>
      ok([
        {
          id: '1',
          name: 'Software and Game Development',
          boxArtUrl: '',
        },
        {
          id: '2',
          name: 'Just Chatting',
          boxArtUrl: '',
        },
      ]),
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
      ]),
    '/bot/status': () =>
      ok({
        connected: true,
        login: 'nomercybot_',
        displayName: 'NoMercyBot_',
        profileImageUrl: null,
      }),
    '/rewards/availability': () =>
      ok({
        channelPointsAvailable: true,
        broadcasterType: 'affiliate',
      }),
    '/rewards': () =>
      ok([
        {
          id: 'r1',
          title: 'Hydrate',
          isEnabled: true,
          isPaused: false,
        },
        {
          id: 'r2',
          title: 'Song request',
          isEnabled: false,
          isPaused: false,
        },
        {
          id: 'r3',
          title: 'Pick a game',
          isEnabled: true,
          isPaused: true,
        },
      ]),
    '/moderation/shield': () => ok({ enabled: false }),
    '/integrations/{provider}/connect': () =>
      ok({ authorizeUrl: 'https://id.kick.com/oauth?x=1', state: 's' }),
  } as const satisfies Record<string, () => Answer>;
}

function answer(method: string, path: string, options: Options | undefined): Answer {
  calls.push({
    method,
    path,
    body: options?.body,
    query: options?.params?.query,
    pathParams: options?.params?.path,
  });

  const match = Object.keys(answers)
    .sort((a, b) => b.length - a.length)
    .find((suffix) => path.endsWith(suffix));

  return match
    ? answers[match]!()
    : ok(null);
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options) => answer('GET', path, options),
    POST: async (path: string, options?: Options) => answer('POST', path, options),
    PUT: async (path: string, options?: Options) => {
      calls.push({
        method: 'PUT',
        path,
        body: options?.body,
        query: undefined,
        pathParams: options?.params?.path,
      });

      return saveRefused
        ? refused()
        : {
            data: { data: { ...streamInfo, ...(options?.body as object) } },
            response: { status: 200, ok: true },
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
      isLive: false,
    }),
  }),
}));

const everyKey = [
  'stream:read',
  'integration:read',
  'live-ops:schedule:read',
  'live-ops:raids:read',
  'live-ops:ads:read',
  'channel:title:write',
  'integration:write',
  'channelbot:read',
];
const access = vi.hoisted(() => ({ held: [] as string[] }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string): boolean => access.held.includes(key),
  }),
}));

const assign = vi.fn<(url: string) => void>();

let mounted: VueWrapper | null = null;
let pinia: Pinia;

beforeEach(() => {
  access.held = everyKey;
  calls.length = 0;
  answers = freshAnswers();
  saveRefused = false;
  assign.mockClear();
  vi.stubGlobal('location', { ...window.location, assign });
  vi.stubGlobal('open', vi.fn<typeof window.open>().mockReturnValue(null));
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function open(
  view?: string,
  queries: QueryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } }),
): Promise<void> {
  // The frame's sticky footer, where a phone-width page moves its Save and Discard.
  document.body.insertAdjacentHTML('beforeend', '<div data-slot="frame-action-footer"></div>');

  const blank = { template: '<div />' };
  const router: Router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/stream',
        name: 'dashboard-stream',
        component: blank,
      },
    ],
  });

  await router.push(view === undefined
    ? '/app/stream'
    : `/app/stream?view=${view}`);

  mounted = mount(StreamView, {
    attachTo: document.body,
    global: {
      plugins: [
        i18n,
        pinia,
        router,
        [VueQueryPlugin, { queryClient: queries }],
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
const titleBox = (): HTMLTextAreaElement =>
  document.body.querySelector<HTMLTextAreaElement>('#stream-title') as HTMLTextAreaElement;
const categoryBox = (): HTMLInputElement =>
  document.body.querySelector<HTMLInputElement>(
    '[data-field="category-search"]',
  ) as HTMLInputElement;
const tagBox = (): HTMLInputElement =>
  document.body.querySelector<HTMLInputElement>('[data-field="tag-input"]') as HTMLInputElement;
const button = (label: string): HTMLButtonElement | undefined =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find(
    (b) => b.textContent?.trim() === label,
  );
const puts = (): Call[] => calls.filter((call) => call.method === 'PUT');

async function type(box: HTMLInputElement | HTMLTextAreaElement, value: string): Promise<void> {
  box.value = value;
  box.dispatchEvent(new Event('input', { bubbles: true }));
  await settle();
}

async function pressEnter(box: HTMLInputElement): Promise<void> {
  box.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
  await settle();
}

describe('the stream info form', () => {
  it('shows what the channel has now and keeps Save off until something changes', async () => {
    await open();

    expect(titleBox().value).toBe('Building the bot');
    expect(text()).toContain('16 / 140');
    expect(text()).toContain('Software and Game Development');
    expect(text()).toContain('coding');
    expect(text()).toContain('English');
    expect(button('Save changes')?.disabled).toBe(true);
  });

  // Owner rule 2026-10-21: below the tablet width the page-level Save and Discard ride in the frame's sticky footer.
  it('puts Save and Discard in the frame action footer below the tablet width', async () => {
    await open();

    const footer = document.body.querySelector('[data-slot="frame-action-footer"]');

    expect(footer?.textContent).toContain('Save changes');
    expect(footer?.textContent).not.toContain('Discard');

    await type(titleBox(), 'Fixing the stream page');

    expect(footer?.textContent).toContain('Discard');
  });

  it('sends the whole stream info with the new title and then has nothing left to save', async () => {
    await open();

    await type(titleBox(), 'Fixing the stream page');
    expect(button('Save changes')?.disabled).toBe(false);
    button('Save changes')?.click();
    await settle();

    expect(puts()).toHaveLength(1);
    expect(puts()[0]!.path.endsWith('/channels/{channelId}/stream')).toBe(true);
    expect(puts()[0]!.pathParams).toMatchObject({ channelId: 'c1' });

    expect(puts()[0]!.body).toEqual({
      title: 'Fixing the stream page',
      gameName: 'Software and Game Development',
      tags: ['coding', 'English'],
      contentLabels: ['Gambling', 'MatureGame'],
      isBrandedContent: false,
    });

    expect(titleBox().value).toBe('Fixing the stream page');
    expect(button('Save changes')?.disabled).toBe(true);
  });

  it('cuts a title at 140 characters', async () => {
    await open();

    await type(titleBox(), 'x'.repeat(150));

    expect(titleBox().value).toHaveLength(140);
    expect(text()).toContain('140 / 140');
  });

  it('keeps the typed title and reports the error when the save is refused', async () => {
    saveRefused = true;
    await open();

    await type(titleBox(), 'Fixing the stream page');
    button('Save changes')?.click();
    await settle();

    expect(titleBox().value).toBe('Fixing the stream page');
    expect(button('Save changes')?.disabled).toBe(false);
    expect(useSaveErrorsStore().items).toHaveLength(1);
  });

  it('asks before another tab throws typed work away, and Keep editing keeps it', async () => {
    await open();
    await type(titleBox(), 'Fixing the stream page');

    const router = mounted!.vm.$router;

    void router.push('/app/stream?view=ads');
    await settle();
    document.body.querySelector<HTMLButtonElement>('[data-unsaved-stay]')?.click();
    await settle();

    expect(router.currentRoute.value.query).toEqual({});
    expect(titleBox().value).toBe('Fixing the stream page');

    void router.push('/app/stream?view=ads');
    await settle();
    document.body.querySelector<HTMLButtonElement>('[data-unsaved-save]')?.click();
    await settle();

    expect(puts()[0]?.body).toMatchObject({ title: 'Fixing the stream page' });
    expect(router.currentRoute.value.query).toEqual({ view: 'ads' });
  });

  it('says a category search failed instead of saying there is no such category', async () => {
    answers['/stream/categories'] = refused;
    await open();

    await type(categoryBox(), 'just');
    await new Promise((done) => setTimeout(done, 400));
    await settle();

    expect(document.body.querySelector('[data-category-error]')).not.toBeNull();
    expect(text()).not.toContain('No category found.');
  });

  it('Discard puts the server values back without a request', async () => {
    await open();

    await type(titleBox(), 'Something else');
    button('Discard')?.click();
    await settle();

    expect(titleBox().value).toBe('Building the bot');
    expect(puts()).toHaveLength(0);
  });

  it('fills the title from a recent title', async () => {
    await open();

    const row = [...document.body.querySelectorAll<HTMLElement>('[data-recent-title]')].find((el) =>
      el.textContent?.includes('Fixing the queue'),
    );

    row?.click();
    await settle();

    expect(titleBox().value).toBe('Fixing the queue');
  });

  it('searches categories on the server and saves the chosen one', async () => {
    await open();

    await type(categoryBox(), 'just');
    await new Promise((done) => setTimeout(done, 400));
    await settle();
    const search = calls.find((call) => call.path.endsWith('/stream/categories'));

    expect(search?.query).toEqual({ query: 'just' });

    const result = [...document.body.querySelectorAll<HTMLElement>('[data-category-result]')].find(
      (el) => el.textContent?.includes('Just Chatting'),
    );

    result?.click();
    await settle();
    button('Save changes')?.click();
    await settle();

    expect(puts()[0]!.body).toEqual({
      title: 'Building the bot',
      gameName: 'Just Chatting',
      tags: ['coding', 'English'],
      contentLabels: ['Gambling', 'MatureGame'],
      isBrandedContent: false,
    });
  });

  it('adds a tag with Enter, removes one, and brings it back with Undo', async () => {
    await open();

    await type(tagBox(), 'speedrun');
    await pressEnter(tagBox());
    expect(text()).toContain('speedrun');

    document.body.querySelector<HTMLButtonElement>('[aria-label="Remove coding"]')?.click();
    await settle();
    expect(text()).not.toContain('Remove coding');
    expect(text()).toContain('Removed coding.');

    button('Undo')?.click();
    await settle();
    expect(document.body.querySelector('[aria-label="Remove coding"]')).not.toBeNull();

    button('Save changes')?.click();
    await settle();
    expect(puts()[0]!.body).toMatchObject({ tags: ['coding', 'English', 'speedrun'] });
  });

  it('stops at 10 tags', async () => {
    answers['/stream'] = () =>
      ok({ ...streamInfo, tags: ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j'] });

    await open();

    await type(tagBox(), 'extra');
    await pressEnter(tagBox());

    expect(document.body.querySelector('[aria-label="Remove extra"]')).toBeNull();
    expect(text()).toContain('10 of 10 tags');
  });

  const labelRow = (title: string): HTMLElement | undefined =>
    [...document.body.querySelectorAll<HTMLElement>('[data-slot="setting-row"]')].find((row) =>
      row.textContent?.includes(title),
    );
  const labelSwitch = (title: string): HTMLButtonElement | null | undefined =>
    labelRow(title)?.querySelector<HTMLButtonElement>('[role="checkbox"]');

  it('shows the content labels as working switches that follow what Twitch has', async () => {
    await open();

    expect(labelSwitch('Gambling')?.getAttribute('aria-checked')).toBe('true');
    expect(labelSwitch('Strong language')?.getAttribute('aria-checked')).toBe('false');
    expect(labelSwitch('Paid promotion')?.getAttribute('aria-checked')).toBe('false');
    expect(labelSwitch('Gambling')?.disabled).toBe(false);
  });

  it('shows the label Twitch sets from the category as a badge, never a switch', async () => {
    await open();

    const row = labelRow('Mature-rated game');

    expect(row?.textContent).toContain('Twitch sets this from your category.');
    expect(row?.querySelector('[role="checkbox"]')).toBeNull();
  });

  it('marks the form changed when a label is switched and sends it with Save', async () => {
    await open();

    labelSwitch('Strong language')?.click();
    await settle();
    expect(button('Save changes')?.disabled).toBe(false);

    labelSwitch('Gambling')?.click();
    labelSwitch('Paid promotion')?.click();
    await settle();
    button('Save changes')?.click();
    await settle();

    const body = puts()[0]!.body as { contentLabels: string[]; isBrandedContent: boolean };

    expect([...body.contentLabels].sort()).toEqual(['MatureGame', 'ProfanityVulgarity']);
    expect(body.isBrandedContent).toBe(true);
    expect(button('Save changes')?.disabled).toBe(true);
  });

  it('is clean again when a switched label is switched back', async () => {
    await open();

    labelSwitch('Strong language')?.click();
    await settle();
    labelSwitch('Strong language')?.click();
    await settle();

    expect(button('Save changes')?.disabled).toBe(true);
  });

  const languageBox = (): HTMLElement | null =>
    document.body.querySelector<HTMLElement>('[data-field="stream-language"]');

  async function chooseLanguage(name: string): Promise<void> {
    Element.prototype.hasPointerCapture = (): boolean => false;
    Element.prototype.releasePointerCapture = (): void => undefined;

    languageBox()?.click();
    await settle();

    const option = [...document.body.querySelectorAll<HTMLElement>('[data-option]')].find(
      (node) => node.textContent?.trim() === name,
    );

    option?.click();
    await settle();
  }

  it('shows the stream language by name in a picker an editor can use', async () => {
    await open();

    expect(languageBox()?.textContent).toContain('English');
    expect(languageBox()?.hasAttribute('disabled')).toBe(false);
  });

  it('sends the chosen language with the rest of the stream info', async () => {
    await open();

    await chooseLanguage('Dutch');
    expect(button('Save changes')?.disabled).toBe(false);
    button('Save changes')?.click();
    await settle();

    expect(puts()[0]!.body).toEqual({
      title: 'Building the bot',
      gameName: 'Software and Game Development',
      tags: ['coding', 'English'],
      contentLabels: ['Gambling', 'MatureGame'],
      isBrandedContent: false,
      language: 'nl',
    });

    expect(button('Save changes')?.disabled).toBe(true);
  });

  it('sends American Sign Language as asl', async () => {
    await open();

    await chooseLanguage('American Sign Language');
    button('Save changes')?.click();
    await settle();

    expect(puts()[0]!.body).toMatchObject({ language: 'asl' });
  });

  it('sends Hong Kong Chinese as zh-hk, named by Intl', async () => {
    await open();

    const hongKong = new Intl.DisplayNames(['en'], { type: 'language' }).of('zh-HK') as string;

    await chooseLanguage(hongKong);
    button('Save changes')?.click();
    await settle();

    expect(puts()[0]!.body).toMatchObject({ language: 'zh-hk' });
  });

  it('is clean again when the language is set back to what Twitch has', async () => {
    await open();

    await chooseLanguage('Dutch');
    await chooseLanguage('English');

    expect(button('Save changes')?.disabled).toBe(true);
  });

  it('shows the language as plain text without the title write key', async () => {
    access.held = ['stream:read'];
    await open();

    expect(languageBox()).toBeNull();
    expect(text()).toContain('English');
  });

  it('shows the labels as badges without the title write key', async () => {
    access.held = ['stream:read'];
    await open();

    expect(labelRow('Gambling')?.querySelector('[role="checkbox"]')).toBeNull();
    expect(labelRow('Gambling')?.textContent).toContain('On');
  });
});

describe('the page header', () => {
  it('says when the last stream ended and how long it ran while offline', async () => {
    await open();

    expect(text()).toContain('Offline');
    expect(text()).toContain('Last stream ended');
    expect(text()).toContain('2 hr 30 min');
  });

  // The live server leaves endedAt and durationSeconds out of a stream it never closed.
  it('gives only the date when the last stream has no end or length', async () => {
    answers['/analytics/streams'] = () =>
      ok([
        {
          streamId: 's1',
          title: '',
          gameName: '',
          startedAt: '2026-08-30T11:11:07+00:00',
        },
      ]);

    await open();

    expect(text()).not.toContain('NaN');
    expect(text()).not.toContain('Last stream ended');
    expect(text()).toContain('Last streamed');
  });
});

const tabLabels = (): string[] => {
  const tabs = document.body.querySelector('[role="tablist"]')?.querySelectorAll('[role="tab"]');

  return [...(tabs ?? [])].map((tab) => tab.textContent?.trim() ?? '');
};

describe('what the person may see', () => {
  it('lists a tab only when its read key is held', async () => {
    access.held = ['stream:read', 'live-ops:ads:read'];
    await open();

    const { overview, ads } = en.dashboard.stream.views;

    expect(tabLabels()).toEqual([overview, ads]);
  });

  it('hides the info, platforms and checklist panels without their keys', async () => {
    access.held = ['live-ops:ads:read'];
    await open();

    expect(document.body.querySelector('#stream-title')).toBeNull();
    expect(document.body.querySelector('[data-platform]')).toBeNull();
    expect(document.body.querySelector('[data-check]')).toBeNull();
  });

  it('shows the platforms panel with the integration read key', async () => {
    access.held = ['integration:read'];
    await open();

    expect(document.body.querySelector('[data-platform]')).not.toBeNull();
    expect(document.body.querySelector('#stream-title')).toBeNull();
  });
});

describe('what the person may change', () => {
  it('opens the content labels for a person who may only read', async () => {
    access.held = ['stream:read'];
    await open();

    const show = button(en.dashboard.stream.info.labelsShow)!;

    expect(show.closest('[inert]')).toBeNull();

    show.click();
    await settle();

    expect(show.getAttribute('aria-expanded')).toBe('true');
  });

  it('shows the title but no Save or Discard without the title write key', async () => {
    access.held = ['stream:read'];
    await open();

    expect(titleBox().closest('[inert]')).not.toBeNull();
    expect(button('Save changes')).toBeUndefined();
    expect(button('Discard')).toBeUndefined();
  });

  it('shows a platform without its Connect button when integrations cannot be changed', async () => {
    access.held = ['integration:read'];
    await open();

    expect(document.body.querySelector('[data-platform="kick"]')).not.toBeNull();
    expect(document.body.querySelector('[data-platform="kick"] button')).toBeNull();
  });
});

describe('where it goes', () => {
  it('promises the stream info only to the platform of this channel', async () => {
    await open();

    expect(text()).toContain('Your stream info goes only to the platform of this channel.');
  });

  it('lists Twitch as connected, Kick as not connected and X Live as not available', async () => {
    await open();

    expect(text()).toContain('Stoney_Eagle');
    expect(text()).toContain('Not connected');
    expect(text()).toContain('Not available yet');
  });

  it('says Sign in again for a dead Twitch or Kick sign-in, never Connected', async () => {
    answers['/integrations/status'] = () =>
      ok(['twitch', 'kick'].map((provider) => ({
        provider,
        connected: false,
        accountName: 'stoney',
        needsReauth: true,
        grantedScopeSets: [],
        capabilities: {},
        loginOnly: false,
      })));

    await open();

    const badgeOf = (provider: string): string | undefined =>
      document.body.querySelector(`[data-platform="${provider}"] [data-slot="status-badge"]`)
        ?.textContent?.trim();

    expect(badgeOf('twitch')).toBe('Sign in again');
    expect(badgeOf('kick')).toBe('Sign in again');
  });

  it('asks the server for the Kick authorize link and goes there after one press', async () => {
    await open();

    document.body.querySelector<HTMLButtonElement>('[data-platform="kick"] button')?.click();
    await settle();

    const connect = calls.find(
      (call) => call.method === 'POST' && call.path.endsWith('/integrations/{provider}/connect'),
    );

    expect(connect?.pathParams).toMatchObject({ channelId: 'c1', provider: 'kick' });
    expect(connect?.body).toMatchObject({ scopeSetKey: 'kick.chat' });
    expect(assign).toHaveBeenCalledWith('https://id.kick.com/oauth?x=1');
  });

  it('disconnects Kick only after it said what stops working', async () => {
    kickConnected();
    await open();

    document.body.querySelector<HTMLButtonElement>('[data-disconnect="kick"]')?.click();
    await settle();

    expect(text()).toContain(
      i18n.global.t('dashboard.stream.platforms.disconnectStops.chat', { platform: 'Kick' }),
    );

    expect(disconnects()).toHaveLength(0);

    document.body.querySelector<HTMLButtonElement>('[data-confirm-action]')?.click();
    await settle();

    expect(disconnects()).toHaveLength(1);
    expect(disconnects()[0]?.pathParams).toMatchObject({ channelId: 'c1', provider: 'kick' });
  });

  it('says why Kick stays connected when it is the only platform', async () => {
    kickConnected();

    answers['/integrations/{provider}/disconnect'] = () => ({
      error: {
        status: 'error',
        message: 'Connect another platform.',
        code: 'LAST_PLATFORM',
      },
      response: { status: 409, ok: false },
    });

    // The confirm dialog watches the app's own query client for the failure it shows.
    queryClient.clear();
    await open(undefined, queryClient);

    document.body.querySelector<HTMLButtonElement>('[data-disconnect="kick"]')?.click();
    await settle();
    document.body.querySelector<HTMLButtonElement>('[data-confirm-action]')?.click();
    await settle();

    expect(document.querySelector('[data-confirm-error]')?.textContent?.trim())
      .toBe(i18n.global.t('errors.lastPlatform'));
  });

  it('keeps the connected Kick row short: a dot by the name and only Disconnect at the end', async () => {
    kickConnected();
    await open();

    const kick = document.body.querySelector('[data-platform="kick"]')!;
    const word = kick.querySelector('[data-slot="status-badge"] .sr-only');

    expect(kick.querySelector('[data-slot="summary-row-trailing"]')?.textContent?.trim())
      .toBe('Disconnect');

    expect(word?.textContent).toBe('Connected');
  });

  it('offers no disconnect without the right to change integrations', async () => {
    kickConnected();
    access.held = ['integration:read'];
    await open();

    expect(document.body.querySelector('[data-disconnect="kick"]')).toBeNull();
  });
});

function kickConnected(): void {
  answers['/integrations/status'] = () =>
    ok([
      {
        provider: 'kick',
        connected: true,
        accountName: 'stoney_kick',
        needsReauth: false,
        grantedScopeSets: [],
        capabilities: {},
        loginOnly: false,
      },
    ]);
}

const disconnects = (): Call[] =>
  calls.filter(
    (call) => call.method === 'POST' && call.path.endsWith('/integrations/{provider}/disconnect'),
  );

describe('before you go live', () => {
  it('counts the rewards that are on and names the shield state', async () => {
    await open();

    expect(text()).toContain('Title and category are set');
    expect(text()).toContain('2 tags added');
    expect(text()).toContain('The bot is in chat');
    expect(text()).toContain('Chat is open to everyone');
  });

  // A reward the streamer switched off is a choice, not a fault: it is named with a gray dot, never red (mockup 10-stream.html:157-158).
  it('names every reward that is off or paused in ONE row, says the on count once, and never marks it as an error', async () => {
    await open();

    const rows: HTMLElement[] = [
      ...document.body.querySelectorAll<HTMLElement>('[data-check^="reward"]'),
    ];

    expect(rows.map((row) => row.textContent?.trim())).toEqual([
      'Off or paused: Song request, Pick a game. 1 of 3 rewards are on.',
    ]);

    expect(rows[0]?.querySelector('[data-tone="off"]')).not.toBeNull();
    expect(text().match(/of 3 rewards are on/g)).toHaveLength(1);
  });

  it('says 1 tag, not 1 tags', async () => {
    answers['/stream'] = () => ok({ ...streamInfo, tags: ['coding'] });
    await open();

    expect(text()).toContain('1 tag added');
    expect(text()).not.toContain('1 tags');
  });

  // A failed shield read must not turn into the green "Chat is open to everyone".
  it('says the shield could not be checked when the read fails', async () => {
    answers['/moderation/shield'] = refused;
    await open();

    expect(text()).toContain('Could not check shield mode');
    expect(text()).not.toContain('Chat is open to everyone');
  });

  it('says all rewards are on when none is off', async () => {
    answers['/rewards'] = () =>
      ok([
        {
          id: 'r1',
          title: 'Hydrate',
          isEnabled: true,
          isPaused: false,
        },
      ]);

    await open();

    expect(text()).toContain('All 1 rewards are on');
    expect(document.body.querySelector('[data-check^="reward-"]')).toBeNull();
  });

  // A channel that is not an Affiliate or Partner has no channel points: "All 0 rewards are on" would be a green lie.
  it('says channel points are not available when the channel is not an Affiliate or Partner', async () => {
    answers['/rewards/availability'] = () =>
      ok({
        channelPointsAvailable: false,
        broadcasterType: '',
      });

    answers['/rewards'] = () => ok([]);

    await open();

    expect(text()).toContain('Channel points are not available on this channel');
    expect(text()).not.toContain('rewards are on');
    expect(document.body.querySelector('[data-check="rewards"] [data-tone="off"]')).not.toBeNull();
  });

  it('warns when the title is empty', async () => {
    answers['/stream'] = () => ok({ ...streamInfo, title: '' });
    await open();

    expect(text()).toContain('Set a title and a category');
  });

  it('says which check failed instead of showing a wrong answer', async () => {
    answers['/rewards'] = refused;
    await open();

    expect(text()).toContain('Could not check the rewards');
    expect(text()).not.toContain('rewards are on');
    expect(text()).not.toContain(' is off');
  });
});

describe('the tabs and the raid tab layout', () => {
  it('draws the tabs the held keys open and nothing else', async () => {
    access.held = ['stream:read', 'live-ops:raids:read'];
    await open();

    const strip = document.body.querySelector('[role="tablist"]');
    const labels = [...(strip?.querySelectorAll('[role="tab"]') ?? [])].map((tab) => tab.textContent?.trim());

    expect(labels).toEqual(['Overview', 'Raid rules']);
  });

  it('puts the raid cards in the page body, whose gap token keeps them apart', async () => {
    access.held = [...everyKey, 'live-ops:raids:write'];
    await open('raids');

    const body = document.body.querySelector('[data-slot="page-body"]');

    expect(body?.querySelector('[data-raid-form]')).not.toBeNull();
    expect(body?.children.length).toBe(2);
  });
});
