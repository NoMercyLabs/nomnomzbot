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
import { afterEach, beforeEach, describe, expect, it, onTestFinished, vi } from 'vitest';
import { ref } from 'vue';
import { createMemoryHistory, createRouter, type Router } from 'vue-router';

import { onTheWire } from '@/api/__tests__/wire';
import { i18n } from '@/i18n';

import PeopleView from '../PeopleView.vue';
import en from '../i18n/en.json';

type Options = {
  params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
  body?: unknown;
};
type Call = {
  method: string;
  path: string;
  query: Record<string, unknown>;
};
type Answer = {
  data?: unknown;
  error?: unknown;
  response: { status: number; ok: boolean };
};

const calls: Call[] = [];
let listAnswer: (role: string | undefined, pageNumber: number) => Answer = () => page([]);
let searchAnswer: (q: string) => Answer = () => ok([]);
let lookupAnswer: (login: string) => Answer = () => ok(null);
let youTubeAnswer: () => Answer = () => ok(null);
let memberGate: Promise<void> = Promise.resolve();
let listGate: Promise<void> = Promise.resolve();

const ok = (data: unknown): Answer => ({ data: { data }, response: { status: 200, ok: true } });
const refused = (): Answer => ({
  error: { status: 'error' },
  response: { status: 403, ok: false },
});
const page = (rows: Record<string, unknown>[], total: number = rows.length): Answer => ({
  data: {
    data: rows,
    hasMore: false,
    nextPage: null,
    total,
  },
  response: { status: 200, ok: true },
});

const person = (login: string, over: Record<string, unknown> = {}) =>
  ({
    id: `t-${login}`,
    platform: 'twitch',
    internalUserId: `u-${login}`,
    username: login,
    displayName: login.toUpperCase(),
    profileImageUrl: null,
    messageCount: 42,
    watchHours: 3.5,
    commandsUsed: 7,
    trustLevel: 'viewer',
    isBanned: false,
    firstSeen: '2026-01-02T10:00:00Z',
    lastSeen: '2026-10-12T10:00:00Z',
    ...over,
  }) as const satisfies Record<string, unknown>;

const everyone: Record<string, unknown>[] = [
  person('alice'),
  person('bob', { trustLevel: 'moderator' }),
  person('cara', { trustLevel: 'vip', internalUserId: null }),
];

const summary = {
  identity: {
    userId: 'u-alice',
    twitchUserId: 't-alice',
    username: 'alice',
    displayName: 'ALICE',
    profileImageUrl: null,
    pronoun: 'she/her',
    altPronoun: 'they/them',
    linkedIdentities: [
      {
        provider: 'kick',
        providerUsername: 'alice_k',
        providerDisplayName: 'AliceOnKick',
        providerAvatarUrl: null,
        isPrimary: false,
      },
    ],
    communityStanding: 'Vip',
    subTier: '1000',
    managementRole: 'LeadModerator',
    memberSinceUtc: null,
    firstSeenUtc: '2026-01-02T10:00:00Z',
  },
  moderationHistory: {
    timeoutCount: 3,
    banCount: 0,
    warningCount: 2,
    messagesDeletedCount: 9,
    lastActionAt: null,
    lastActionType: null,
    lastWarningAt: '2026-09-04T12:00:00Z',
  },
  trust: { trustScore: 777, heatScore: 888 },
  activity: null,
  streak: {
    currentStreak: 5,
    maxStreak: 11,
    lastSeenDate: '2026-10-12',
  },
  economy: {
    wallet: {
      id: 'w-alice',
      viewerUserId: 'u-alice',
      viewerTwitchUserId: 't-alice',
      viewerDisplayName: 'ALICE',
      viewerAvatarUrl: null,
      balance: 4321,
      lifetimeEarned: 9000,
      lifetimeSpent: 4679,
      isFrozen: true,
      lastActivityAt: null,
    },
    giveawayEntryCount: 6,
    giveawayWinCount: 1,
    leaderboardOptedOut: true,
  },
  permits: {
    activePermits: [],
    ageConsentGranted: null,
    ageConsentConfirmedUtc: null,
  },
  overrides: { shoutoutMessageTemplate: 'Go follow {name}!', ttsVoice: null },
  commandUsage: { totalCommandsUsed: 14, lastUsedUtc: null },
  freeFormData: [{ key: 'favorite game', value: 'Celeste' }],
  recentQuotes: [
    {
      id: 'q1',
      number: 42,
      text: 'never trust a bot',
      quotedDisplayName: 'ALICE',
      contextGame: null,
      quotedAt: null,
      createdAt: '2026-08-01T10:00:00Z',
    },
  ],
  totalQuoteCount: 3,
};

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string, options?: Options): Promise<Answer> => {
      calls.push({
        method: 'GET',
        path,
        query: options?.params?.query ?? {},
      });

      if (path.endsWith('/community/search'))
        return searchAnswer(String(options?.params?.query?.q ?? ''));

      if (path.endsWith('/community/lookup'))
        return lookupAnswer(String(options?.params?.query?.login ?? ''));

      if (path.endsWith('/community/youtube/members'))
        return youTubeAnswer();

      if (path.endsWith('/community')) {
        await listGate;

        return listAnswer(
          options?.params?.query?.role as string | undefined,
          Number(options?.params?.query?.Page ?? 1),
        );
      }

      if (path.endsWith('/community/{userId}')) {
        await memberGate;

        // Without a platform the bot means Twitch.
        const platform = options?.params?.query?.platform ?? 'twitch';
        const listed = everyone.find(
          (row) => row.id === options?.params?.path?.userId && row.platform === platform,
        );

        return ok({
          banHistory: [],
          recentActivity: [],
          isVip: false,
          ...(listed ??
            person('dave', {
              id: 't-dave',
              messageCount: 321,
              internalUserId: 'u-dave',
            })),
        });
      }

      if (path.endsWith('/profile'))
        return ok(onTheWire(summary));

      return ok(null);
    },
  },
}));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({
    channelId: ref('c1'),
    current: ref({ login: 'owner', provider: 'twitch' }),
  }),
}));

const ROW_HEIGHT = 56;
const VIEWPORT_HEIGHT = 600;

let mounted: VueWrapper | null = null;
let pinia: Pinia;
let router: Router;

beforeEach(() => {
  calls.length = 0;
  localStorage.clear();

  listAnswer = (role) => {
    if (role === 'moderator')
      return page([everyone[1]!], 1);

    if (role === 'vip')
      return page([everyone[2]!], 1);

    return page(everyone);
  };

  searchAnswer = () => ok([]);
  lookupAnswer = () => ok(null);
  youTubeAnswer = () => ok(null);
  memberGate = Promise.resolve();
  listGate = Promise.resolve();
  pinia = createPinia();
  setActivePinia(pinia);
  i18n.global.mergeLocaleMessage('en', en);

  // jsdom has no layout: the virtual list gets a viewport and a row height, as in VirtualList.spec.ts.
  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe(): void {}
      unobserve(): void {}
      disconnect(): void {}
    },
  );

  const sizeOf = (element: Element): number =>
    element.hasAttribute('data-virtual-scroll')
      ? VIEWPORT_HEIGHT
      : ROW_HEIGHT;

  vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockImplementation(function (
    this: HTMLElement,
  ) {
    return sizeOf(this);
  });

  vi.spyOn(HTMLElement.prototype, 'clientHeight', 'get').mockImplementation(function (
    this: HTMLElement,
  ) {
    return sizeOf(this);
  });

  vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockReturnValue(300);

  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (
    this: HTMLElement,
  ) {
    return {
      width: 300,
      height: sizeOf(this),
      top: 0,
      left: 0,
      right: 300,
      bottom: sizeOf(this),
      x: 0,
      y: 0,
    } as DOMRect;
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

const settle = async (): Promise<void> => {
  await flushPromises();
  await new Promise((done) => setTimeout(done, 0));
  await flushPromises();
};

async function open(url: string = '/app/people'): Promise<void> {
  const blank = { template: '<div />' };

  router = createRouter({
    history: createMemoryHistory(),
    routes: [
      {
        path: '/app/people',
        name: 'dashboard-people',
        component: blank,
      },
    ],
  });

  await router.push(url);

  mounted = mount(PeopleView, {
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
  ...document.body.querySelectorAll<HTMLElement>('[data-person-row]'),
];
const tab = (label: string): HTMLElement =>
  [...document.body.querySelectorAll<HTMLElement>('[role="tab"]')].find((t) =>
    t.textContent?.trim().startsWith(label),
  ) as HTMLElement;
const profileCalls = (): Call[] => calls.filter((call) => call.path.endsWith('/profile'));
const DEBOUNCE_WAIT = 400;

const typeSearch = async (value: string): Promise<void> => {
  const input = document.body.querySelector('input[type="search"]') as HTMLInputElement;

  input.value = value;
  input.dispatchEvent(new Event('input', { bubbles: true }));
  await new Promise((done) => setTimeout(done, DEBOUNCE_WAIT));
  await settle();
};

const memberCalls = (): Call[] => calls.filter((call) => call.path.endsWith('/community/{userId}'));

const enter = (): void => {
  const input = document.body.querySelector('input[type="search"]') as HTMLInputElement;

  input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
};

const searchCalls = (): Call[] => calls.filter((call) => call.path.endsWith('/community/search'));
const lookupCalls = (): Call[] => calls.filter((call) => call.path.endsWith('/community/lookup'));
const results = (): HTMLElement[] => [
  ...document.body.querySelectorAll<HTMLElement>('[data-search-result]'),
];
const lookupButton = (): HTMLButtonElement | undefined =>
  [...document.body.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
    b.textContent?.includes('Look up on Twitch'),
  );
const option = (id: string, label: string, inChannel: boolean, platform = 'twitch') =>
  ({
    id,
    platform,
    label,
    subLabel: `@${label.toLowerCase()}`,
    imageUrl: null,
    inChannel,
  }) as const satisfies Record<string, unknown>;

// A desktop window: every min-width query matches.
function onDesktop(): void {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: query.includes('min-width'),
    media: query,
    addEventListener: (): void => undefined,
    removeEventListener: (): void => undefined,
  }));
}

describe('PeopleView', () => {
  // Same list header as Commands: the sort leads the page bar, the search sits at the right of the panel header.
  it('puts the sort in the page bar and only the search in the list panel header', async () => {
    onDesktop();
    await open();

    const bar = document.body.querySelector('[data-slot="page-bar"]')!;
    const head = document.body.querySelector('[data-slot="list-detail-list"] [data-slot="panel-card"] header')!;

    expect(bar.querySelector('[data-segmented]')?.textContent).toContain('A to Z');
    expect(head.querySelector('[data-segmented]')).toBeNull();
    expect(head.querySelector('[data-slot="search-field"]')).not.toBeNull();
  });

  it('lists the people from the bot with the last seen time and a role icon', async () => {
    await open();

    expect(rows().map((row) => row.textContent)).toEqual([
      expect.stringContaining('ALICE'),
      expect.stringContaining('BOB'),
      expect.stringContaining('CARA'),
    ]);

    expect(rows()[0]!.textContent).toContain('Last seen');
    expect(rows()[1]!.querySelector('[aria-label="Moderator"]')).not.toBeNull();
    expect(rows()[2]!.querySelector('[aria-label="VIP"]')).not.toBeNull();
    expect(rows()[0]!.querySelector('[aria-label="Moderator"]')).toBeNull();
    expect(text()).toContain('3 people');
  });

  // Stoney 2026-10-14: "lazy load all users known to my channel, so i never have to search for someone
  // already known to me".
  it('loads the next page when the list reaches its end, with no button to press', async () => {
    listAnswer = (_role, pageNumber) =>
      pageNumber === 1
        ? {
            ...page(everyone, 4),
            data: {
              data: everyone,
              hasMore: true,
              nextPage: 2,
              total: 4,
            },
          }
        : page([person('dana')], 4);

    onDesktop();
    await open();

    expect(document.body.querySelector('[data-slot="show-more"]')).toBeNull();

    mounted!.findComponent({ name: 'VirtualList' }).vm.$emit('end');
    await settle();

    // The everyone list only; the moderator and VIP lists ask for their totals beside it.
    const pages = calls
      .filter((call) => call.path.endsWith('/community') && !call.query.role)
      .map((call) => call.query.Page);

    expect(pages).toEqual([1, 2]);
    expect(rows().at(-1)!.textContent).toContain('DANA');
  });

  // On a phone the card grows with its rows, so its end is always in view: it fetched every page by itself.
  it('keeps the first page on a phone until Show more is pressed', async () => {
    const first = Array.from({ length: 50 }, (_, index) =>
      person(`p${index}`));

    listAnswer = (_role, pageNumber) =>
      pageNumber === 1
        ? {
            data: {
              data: first,
              hasMore: true,
              nextPage: 2,
              total: 51,
            },
            response: { status: 200, ok: true },
          }
        : page([person('dana')], 51);

    const pages = () =>
      calls
        .filter((call) => call.path.endsWith('/community') && !call.query.role)
        .map((call) => call.query.Page);

    await open();
    mounted!.findComponent({ name: 'VirtualList' }).vm.$emit('end');
    await settle();

    const more = document.body.querySelector<HTMLButtonElement>('[data-slot="show-more"]');

    expect(pages()).toEqual([1]);
    expect(more?.textContent).toContain('1 left');

    more!.click();
    await settle();

    expect(pages()).toEqual([1, 2]);
    expect(document.body.querySelector('[data-slot="show-more"]')).toBeNull();
  });

  it('puts the total of each list on its tab', async () => {
    listAnswer = (role) => {
      if (role === 'moderator')
        return page([everyone[1]!], 4);

      if (role === 'vip')
        return page([everyone[2]!], 2);

      return page(everyone, 120);
    };

    await open();

    expect(tab('All').textContent).toContain('120');
    expect(tab('Moderators').textContent).toContain('4');
    expect(tab('VIPs').textContent).toContain('2');
  });

  // Stoney, 2026-11-10: "we need analytics and all those features we have from twitch to match".
  it('opens the YouTube members tab on the members YouTube lists, with their number on the tab', async () => {
    youTubeAnswer = () =>
      ok({
        access: 'allowed',
        members: [
          {
            channelId: 'UCmember1',
            displayName: 'Marci',
            profileImageUrl: null,
            levelId: 'level-gold',
            levelName: 'Gold',
            memberSince: '2026-03-01T10:00:00Z',
            totalMonths: 8,
          },
        ],
        levels: [],
        total: 42,
        nextPageToken: null,
      });

    await open('/app/people?view=youtube');

    expect(tab('YouTube members').textContent).toContain('42');
    expect(document.body.querySelector('[data-youtube-member]')?.textContent).toContain('Marci');
    expect(rows()).toHaveLength(0);
    expect(document.body.querySelector('input[type="search"]')).toBeNull();
  });

  it('puts no number on the YouTube members tab when the bot may not read them', async () => {
    youTubeAnswer = () =>
      ok({
        access: 'not_enabled',
        members: [],
        levels: [],
        total: 0,
        nextPageToken: null,
      });

    await open();

    expect(tab('YouTube members').textContent?.trim()).toBe('YouTube members');
  });

  it('asks the bot for the moderators when that tab opens, and lists only them', async () => {
    await open('/app/people?view=moderator');

    expect(
      calls.some((call) => call.path.endsWith('/community') && call.query.role === 'moderator'),
    ).toBe(true);

    expect(rows().map((row) => row.textContent)).toEqual([expect.stringContaining('BOB')]);
    expect(text()).toContain('People who moderate your channel.');
  });

  // Stoney 2026-10-14: "The full profile view page is the old broken version". The person beside the list is the
  // same profile the dialog shows: header, tabs, the moderation the bot counted, and the actions.
  it('opens the person named in ?u= in the full profile, and reads their profile once', async () => {
    await open('/app/people?u=alice');

    const detail = document.body.querySelector('[data-person-detail]') as HTMLElement;

    expect(profileCalls()).toHaveLength(1);
    expect(profileCalls()[0]!.path).toContain('/community/{userId}/profile');
    expect(detail.querySelector('[data-slot="profile-view"]')).not.toBeNull();
    expect(detail.querySelector('h2')!.textContent).toBe('ALICE');
    expect(detail.textContent).toContain('she/her');
    expect(detail.querySelector('[data-profile-actions]')!.textContent).toMatch(/Timeouts\s*3/);

    expect(detail.querySelector('[data-profile-actions]')!.textContent).toMatch(
      /Messages deleted\s*9/,
    );

    expect(detail.textContent).toContain('Watch streak');
    expect(detail.querySelector('[data-profile-shoutout]')).not.toBeNull();
    expect(detail.querySelector('[data-profile-ban]')).not.toBeNull();
    expect(rows()[0]!.querySelector('button')!.getAttribute('aria-pressed')).toBe('true');
  });

  // The profile dialog's Open full page link carries its tab, so the page opens on that tab.
  it('opens the profile tab named in ?tab=, and keeps a picked tab in the address', async () => {
    await open('/app/people?u=alice&tab=moderation');

    const active = (): string | undefined =>
      document.body
        .querySelector('[data-person-detail] [role="tab"][data-state="active"]')
        ?.textContent?.trim();

    expect(active()).toBe('Moderation');

    const data = Array.from(
      document.body.querySelectorAll<HTMLElement>('[data-person-detail] [role="tab"]'),
    ).find((tab) => tab.textContent?.trim() === 'Data');

    data!.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, button: 0 }));
    await flushPromises();

    expect(router.currentRoute.value.query.tab).toBe('data');
    expect(active()).toBe('Data');
  });

  it('opens another person on their Overview, not on the tab of the last one', async () => {
    await open('/app/people?u=alice&tab=moderation');

    rows()[1]!.querySelector('button')!.click();
    await flushPromises();

    expect(router.currentRoute.value.query.u).not.toBe('alice');
    expect(router.currentRoute.value.query.tab).toBeUndefined();
  });

  it('shows every stored fact of the person in words: identity, points and data', async () => {
    await open('/app/people?u=alice');

    const detail = document.body.querySelector('[data-person-detail]') as HTMLElement;
    const points = detail.querySelector('[data-slot="profile-points"]')!.textContent;
    const data = detail.querySelector('[data-slot="profile-data"]')!.textContent;

    expect(detail.querySelector('[data-profile-pronouns]')?.textContent).toBe(
      'she/her · they/them',
    );

    expect(detail.textContent).toMatch(/Other platforms\s*kick: AliceOnKick/);
    expect(detail.textContent).toMatch(/Manages the channel as\s*Lead moderator/);
    expect(detail.textContent).toMatch(/Best watch streak\s*11 streams in a row/);

    expect(detail.querySelector('[data-profile-actions]')!.textContent).toMatch(
      /Last warning\s*Sep\u00A04,\u00A02026/,
    );

    expect(points).toMatch(/Balance\s*4,321/);
    expect(points).toMatch(/Frozen\s*Yes/);
    expect(points).toMatch(/Giveaways won\s*1/);
    expect(points).toMatch(/Leaderboard\s*Hidden by their choice/);
    expect(data).toMatch(/Confirmed 18\+ for games\s*Not asked yet/);
    expect(data).toMatch(/Own shoutout line\s*Go follow \{name\}!/);
    expect(data).toMatch(/Commands used\s*7/);
    expect(data).toMatch(/#42\s*never trust a bot/);
    expect(data).toContain('2 more quotes');
    expect(data).toMatch(/favorite game\s*Celeste/);
  });

  it('names the subscription tier in words, not the raw Twitch code', async () => {
    await open('/app/people?u=alice');

    expect(text()).toContain('Tier 1');
    expect(text()).not.toContain('1000');
  });

  it('names the gifter of a gifted subscription in the profile', async () => {
    const listed = everyone[0]!;

    everyone[0] = person('alice', { gifted: true, gifter: 'Kana' });

    onTestFinished(() => {
      everyone[0] = listed;
    });

    await open('/app/people?u=alice');

    const detail = document.body.querySelector('[data-person-detail]') as HTMLElement;

    expect(detail.textContent).toMatch(/Gifted by\s*Kana/);
  });

  // Until a person is open the list has the full width, with no empty pane beside it.
  it('shows one People list and no detail pane while nobody is open', async () => {
    await open();

    const headings: string[] = Array.from(document.body.querySelectorAll('h2')).map(
      (h) => h.textContent?.trim() ?? '',
    );

    expect(headings.filter((heading) => heading === 'People')).toHaveLength(1);
    expect(document.body.querySelector('[data-slot="list-detail-detail"]')).toBeNull();
  });

  it('selects a person on a click and writes their platform and id to the address', async () => {
    await open();
    rows()[1]!.querySelector<HTMLButtonElement>('button')!.click();
    await settle();

    expect(router.currentRoute.value.query.u).toBe('twitch:t-bob');
    expect(document.body.querySelector('[data-person-detail] h2')?.textContent).toBe('BOB');
  });

  it('lists two people who share the number 55 on Twitch and Kick, and opens each on their own page', async () => {
    everyone.push(
      person('tia', { id: '55' }),
      person('kai', { id: '55', platform: 'kick' }),
    );

    onTestFinished(() => {
      everyone.splice(-2);
    });

    const pressed = (): (string | null | undefined)[] =>
      rows().map((row) => row.querySelector('button')?.getAttribute('aria-pressed'));

    const heading = (): string | null | undefined =>
      document.body.querySelector('[data-person-detail] h2')?.textContent;

    const platforms = (): (string | null | undefined)[] =>
      rows().map((row) => row.querySelector('[data-platform-mark] + .sr-only')?.textContent);

    await open();
    expect(rows()).toHaveLength(5);
    expect(platforms()).toEqual(['Twitch', 'Twitch', 'Twitch', 'Twitch', 'Kick']);

    rows()[4]!.querySelector('button')!.click();
    await settle();
    expect(router.currentRoute.value.query.u).toBe('kick:55');
    expect(heading()).toBe('KAI');
    expect(pressed()).toEqual(['false', 'false', 'false', 'false', 'true']);

    rows()[3]!.querySelector('button')!.click();
    await settle();
    expect(router.currentRoute.value.query.u).toBe('twitch:55');
    expect(heading()).toBe('TIA');
    expect(pressed()).toEqual(['false', 'false', 'false', 'true', 'false']);
  });

  it('opens the Twitch person for an old link with a login that a Kick person has too', async () => {
    everyone.unshift(person('alice', {
      id: '55',
      platform: 'kick',
      displayName: 'Kick Alice',
    }));

    onTestFinished(() => {
      everyone.shift();
    });

    await open('/app/people?u=alice');

    expect(document.body.querySelector('[data-person-detail] h2')?.textContent).toBe('ALICE');
  });

  it('closes the open profile on Escape and keeps the rest of the address', async () => {
    await open('/app/people?u=alice&view=moderator');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();

    expect(router.currentRoute.value.query.u).toBeUndefined();
    expect(router.currentRoute.value.query.view).toBe('moderator');
    expect(document.body.querySelector('[data-person-detail] h2')?.textContent).not.toBe('ALICE');
  });

  // Stoney 2026-10-18: "all overlay pannels need a close button". The profile beside the list closes with a button.
  it('closes the open profile with its close button and keeps the rest of the address', async () => {
    await open('/app/people?u=alice&view=moderator');

    const close = document.body.querySelector<HTMLButtonElement>(
      '[data-person-detail] [data-person-close]',
    );

    expect(close?.getAttribute('aria-label')).toBe('Close');
    close!.click();
    await settle();

    expect(router.currentRoute.value.query.u).toBeUndefined();
    expect(router.currentRoute.value.query.view).toBe('moderator');
    expect(document.body.querySelector('[data-person-detail]')).toBeNull();
  });

  // P6c defect A: Escape with the Timeout menu open closed the menu and the whole profile in one keypress.
  it('leaves the profile open when Escape is pressed with a menu open', async () => {
    await open('/app/people?u=alice');

    const menu = document.createElement('div');

    menu.setAttribute('role', 'menu');
    menu.setAttribute('data-state', 'open');
    document.body.append(menu);
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    menu.remove();

    expect(router.currentRoute.value.query.u).toBe('alice');
  });

  it('leaves the profile open when Escape is pressed while typing in the search', async () => {
    await open('/app/people?u=alice');

    const input = document.body.querySelector('input[type="search"]') as HTMLInputElement;

    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();

    expect(router.currentRoute.value.query.u).toBe('alice');
  });

  it('closes the profile on browser Back after a person was picked', async () => {
    await open();
    rows()[1]!.querySelector<HTMLButtonElement>('button')!.click();
    await settle();
    router.back();
    await settle();

    expect(router.currentRoute.value.query.u).toBeUndefined();
    expect(document.body.querySelector('[data-person-detail] h2')?.textContent).not.toBe('BOB');
  });

  it('never reads the profile of a person without an internal id, and still shows what the bot has', async () => {
    await open('/app/people?u=cara');

    expect(profileCalls()).toHaveLength(0);
    expect(document.body.querySelector('[data-person-detail] h2')?.textContent).toBe('CARA');
    expect(text()).toContain('42');
  });

  // Stoney 2026-10-15 (b50c3266b): "standing shows". The moderator profile shows the trust score the bot
  // keeps; the heat score stays internal.
  it('shows the trust score in the standing and never the heat score', async () => {
    await open('/app/people?u=alice');

    expect(text()).toContain('777');
    expect(text()).not.toContain('888');
  });

  it('says nobody matches a search that finds no one and offers the Twitch lookup', async () => {
    await open();
    await typeSearch('zzz');

    expect(results()).toHaveLength(0);
    expect(text()).toContain('Nobody matches "zzz".');
    expect(lookupButton()).toBeDefined();
    expect(lookupButton()!.getAttribute('data-variant')).toBe('outline');
  });

  it('searches every known user on the bot, not only the loaded rows, after a pause in typing', async () => {
    searchAnswer = () => ok([option('t-dave', 'DAVE', false), option('t-alice', 'ALICE', true)]);
    await open();
    await typeSearch('dav');

    expect(searchCalls()).toHaveLength(1);
    expect(searchCalls()[0]!.query).toMatchObject({ q: 'dav', scope: 'all' });

    expect(results().map((row) => row.textContent)).toEqual([
      expect.stringContaining('DAVE'),
      expect.stringContaining('ALICE'),
    ]);

    expect(rows()).toHaveLength(0);
  });

  it('marks a result that is not in this channel in plain text, and only that one', async () => {
    searchAnswer = () => ok([option('t-dave', 'DAVE', false), option('t-alice', 'ALICE', true)]);
    await open();
    await typeSearch('a');

    expect(results()[0]!.textContent).toContain('Not in this channel');
    expect(results()[1]!.textContent).not.toContain('Not in this channel');
  });

  it('opens the Kick person, not the Twitch person with the same name and number', async () => {
    searchAnswer = () => ok([
      option('55', 'crumb_tv', false, 'kick'),
      option('55', 'crumb_tv', false),
    ]);

    await open();
    await typeSearch('crumb');
    results()[0]!.querySelector<HTMLButtonElement>('button')!.click();
    await settle();

    expect(router.currentRoute.value.query.u).toBe('kick:55');
  });

  it('counts one hit as one person, not one people', async () => {
    searchAnswer = () => ok([option('t-dave', 'DAVE', true)]);
    await open();
    await typeSearch('dav');

    expect(document.body.textContent).toContain('1 person');
    expect(document.body.textContent).not.toContain('1 people');
  });

  it('makes no request for the full person while the name is only being typed', async () => {
    searchAnswer = () => ok([option('t-dave', 'DAVE', false)]);
    await open();
    await typeSearch('dav');

    expect(memberCalls()).toHaveLength(0);
    expect(profileCalls()).toHaveLength(0);
    expect(results()[0]!.textContent).toContain('DAVE');
    expect(results()[0]!.textContent).not.toContain('Last seen');
    expect(document.body.querySelector('[data-person-detail]')).toBeNull();
  });

  it('on Enter shows the seeded name at once and fills in the rest as each part arrives', async () => {
    let release: () => void = () => undefined;

    memberGate = new Promise<void>((done) => {
      release = done;
    });

    searchAnswer = () => ok([option('t-dave', 'DAVE', false)]);
    await open();
    await typeSearch('dav');
    enter();
    await settle();

    expect(router.currentRoute.value.query.u).toBe('twitch:t-dave');
    expect(memberCalls()).toHaveLength(1);
    const detail = document.body.querySelector('[data-person-detail]') as HTMLElement;

    expect(detail.textContent).toContain('DAVE');
    expect(detail.textContent).toContain('@dave');
    expect(detail.textContent).not.toContain('321');
    expect(detail.querySelector('[data-profile-loading]')).not.toBeNull();
    expect(profileCalls()).toHaveLength(0);

    release();
    await settle();

    expect(detail.textContent).toContain('321');
    expect(detail.querySelector('[data-profile-loading]')).toBeNull();
    expect(profileCalls()).toHaveLength(1);
  });

  it('opens the same detail when a result is picked with the mouse', async () => {
    searchAnswer = () => ok([option('t-dave', 'DAVE', false)]);
    await open();
    await typeSearch('dav');
    results()[0]!.querySelector<HTMLButtonElement>('button')!.click();
    await settle();

    expect(router.currentRoute.value.query.u).toBe('twitch:t-dave');
    expect(memberCalls()).toHaveLength(1);
  });

  it('looks the typed name up on Twitch only when the button is pressed, then shows that person', async () => {
    memberGate = new Promise<void>(() => undefined);

    lookupAnswer = () =>
      ok({
        id: 't-newbie',
        login: 'newbie',
        displayName: 'Newbie',
        profileImageUrl: null,
        createdAt: '2026-10-01T00:00:00Z',
      });

    await open();
    await typeSearch('newbie');
    expect(lookupCalls()).toHaveLength(0);

    lookupButton()!.click();
    await settle();

    expect(lookupCalls()).toHaveLength(1);
    expect(lookupCalls()[0]!.query).toMatchObject({ login: 'newbie' });
    expect(router.currentRoute.value.query.u).toBe('twitch:t-newbie');
    expect(document.body.querySelector('[data-person-detail]')!.textContent).toContain('Newbie');
  });

  it('says so when Twitch has no such account and shows no person', async () => {
    lookupAnswer = () => ({
      error: { code: 'TWITCH_USER_NOT_FOUND' },
      response: { status: 404, ok: false },
    });

    await open();
    await typeSearch('ghost');
    lookupButton()!.click();
    await settle();

    expect(text()).toContain('Twitch has no account named "ghost".');
    expect(router.currentRoute.value.query.u).toBeUndefined();
  });

  it('shows the tab list again when the search is cleared', async () => {
    await open();
    await typeSearch('zzz');
    await typeSearch('');

    expect(rows()).toHaveLength(3);
    expect(lookupButton()).toBeUndefined();
  });

  it('shows an error with a retry when the bot refuses the list, not an empty list', async () => {
    listAnswer = () => refused();
    await open();

    expect(rows()).toHaveLength(0);

    expect(document.body.querySelector('[data-slot="panel-error"]')?.textContent).toContain(
      'The people list could not load.',
    );
  });

  it('says the list is empty when the bot has seen nobody', async () => {
    listAnswer = () => page([], 0);
    await open();

    expect(document.body.querySelector('[data-slot="panel-empty"]')?.textContent).toContain(
      'has not seen anyone',
    );
  });

  it('says nobody matches a search miss on the Subscribers tab, not that Twitch lists none', async () => {
    await open('/app/people?view=subscriber');
    await typeSearch('zzz');

    expect(text()).toContain('Nobody matches "zzz".');
  });

  it('opens the Subscribers tab on the people Twitch lists and marks a gifted sub without naming the gifter in the row', async () => {
    listAnswer = (role) =>
      role === 'subscriber'
        ? page(
            [person('sam', { gifted: true, gifter: 'Kana' }), person('tess', { gifted: false })],
            2,
          )
        : page([], 0);

    await open('/app/people?view=subscriber');

    expect(rows().map((row) => row.getAttribute('data-gifted'))).toEqual(['true', 'false']);
    expect(rows()[0]!.textContent).not.toContain('Kana');
    expect(rows()[0]!.querySelector('[aria-label="Gifted Twitch subscription"]')).not.toBeNull();
    expect(rows()[1]!.querySelector('[aria-label="Gifted Twitch subscription"]')).toBeNull();
    expect(tab('Twitch subscribers').hasAttribute('disabled')).toBe(false);
    expect(tab('Twitch subscribers').textContent).toContain('2');
  });

  it('asks the bot who is new and shows its total, whoever stands on the first page of All', async () => {
    listAnswer = (role) =>
      role === 'new'
        ? page([person('nia')], 73)
        : page(everyone, 718);

    await open('/app/people?view=new');

    expect(rows().map((row) => row.textContent)).toEqual([expect.stringContaining('NIA')]);
    expect(tab('New').textContent).toContain('73');
    expect(text()).toContain('73 people');
  });

  it('opens the Regulars tab on the regular list of the bot', async () => {
    listAnswer = (role) =>
      role === 'regular'
        ? page([person('rex')], 1)
        : page([], 0);

    await open('/app/people?view=regular');

    expect(rows().map((row) => row.textContent)).toEqual([expect.stringContaining('REX')]);
    expect(calls.some((call) => call.query.role === 'regular')).toBe(true);
  });

  it('shows the real total in the list header, not the number of rows loaded so far', async () => {
    listAnswer = (role) =>
      role === undefined
        ? page(everyone, 718)
        : page([], 0);

    await open();

    expect(text()).toContain('718 people');
    expect(text()).not.toContain('3 people');
  });

  const sortChoice = (label: string): HTMLElement =>
    [...document.body.querySelectorAll<HTMLElement>('[data-segment]')].find(
      (item) => item.textContent?.trim() === label,
    ) as HTMLElement;
  const firstWords = (): string[] =>
    rows().map((row) => row.querySelector('[data-person-name]')?.textContent ?? '');

  it('asks the bot for name order on A to Z and remembers the choice', async () => {
    listAnswer = (role) =>
      role
        ? page([], 0)
        : page([person('zed'), person('mia')], 2);

    await open();
    expect(calls.some((call) => call.query.Sort !== undefined)).toBe(false);

    sortChoice('A to Z').click();
    await settle();

    expect(calls.some((call) => call.query.Sort === 'name' && call.query.role === undefined)).toBe(
      true,
    );

    expect(JSON.parse(localStorage.getItem('nnz.people.sort') ?? '')).toEqual({
      key: 'alphabetical',
      direction: 'asc',
    });

    document.body.querySelector<HTMLElement>('[data-list-sort-flip]')!.click();
    await settle();
    expect(calls.some((call) => call.query.Sort === 'name' && call.query.Order === 'desc')).toBe(true);

    mounted!.unmount();
    mounted = null;
    await open();

    expect(sortChoice('A to Z').getAttribute('data-state')).toBe('on');
  });

  it.each(['vip', 'subscriber', 'new'])('asks the bot for the %s tab in name order and keeps that order', async (role) => {
    listAnswer = (asked) =>
      asked === role
        ? page([person('zed'), person('abe')], 2)
        : page([], 0);

    localStorage.setItem('nnz.people.sort', 'alphabetical');
    await open(`/app/people?view=${role}`);

    expect(firstWords()).toEqual(['ZED', 'ABE']);
    expect(calls.some((call) => call.query.role === role && call.query.Sort === 'name')).toBe(true);
  });

  it('shows a loading state, not "not found", until the lists load for the login in ?u=', async () => {
    let release: () => void = () => undefined;

    listGate = new Promise<void>((done) => {
      release = done;
    });

    await open('/app/people?u=alice');

    expect(text()).not.toContain('Nobody in the loaded lists');
    expect(document.body.querySelector('[data-state="loading"]')).not.toBeNull();

    release();
    await settle();

    expect(text()).not.toContain('Nobody in the loaded lists');
    expect(document.body.querySelector('[data-person-close]')).not.toBeNull();
  });

  it('says when the login in ?u= is not in the loaded lists', async () => {
    await open('/app/people?u=nobody');

    expect(text()).toContain('Nobody in the loaded lists has the login "nobody".');
  });
});
