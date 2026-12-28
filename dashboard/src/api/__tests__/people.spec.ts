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
import { createPinia, setActivePinia } from 'pinia';
import { createApp, ref, type App } from 'vue';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import en from '@/i18n/locales/en.json';
import nl from '@/i18n/locales/nl.json';
import { personOn } from '@/lib/person';
import { useSaveErrorsStore } from '@/stores/saveErrors';

import {
  communityListKey,
  shoutoutOutcomeKey,
  useAddNote,
  useCommunityList,
  useLiftBan,
  useShoutout,
  useTimeout,
  useUnban,
  useUserNotes,
  useViewerProfile,
  userNotesKey,
  viewerProfileKey,
  type UserNote,
} from '../people';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};
type Call = [
  path: string,
  init: {
    params?: { path?: Record<string, unknown>; query?: Record<string, unknown> };
    body?: unknown;
  },
];

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  POST: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  PUT: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  DELETE: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  use: (): undefined => undefined,
}));

vi.mock('../client', () => ({ client: http }));

const ok = { ok: true, status: 200 } as const satisfies Answer['response'];
const channel = 'c1';
const viewer = personOn('twitch', 't1');
const settle = (): Promise<void> => new Promise((done) => setTimeout(done, 0));

const person = (id: string) =>
  ({
    id,
    internalUserId: null,
    username: id,
    displayName: id,
    profileImageUrl: null,
    messageCount: 1,
    watchHours: 1,
    commandsUsed: 0,
    trustLevel: 'viewer',
    isBanned: false,
    firstSeen: '2026-01-01T00:00:00Z',
    lastSeen: '2026-01-02T00:00:00Z',
  }) as const satisfies Record<string, unknown>;

function mount<T>(use: () => T): {
  queries: QueryClient;
  hook: T;
  inbox: ReturnType<typeof useSaveErrorsStore>;
} {
  const queries: QueryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const pinia = createPinia();

  setActivePinia(pinia);
  let hook!: T;
  const app: App = createApp({
    setup() {
      hook = use();

      return () => null;
    },
  });

  app.use(pinia);
  app.use(VueQueryPlugin, { queryClient: queries });
  app.mount(document.createElement('div'));

  return {
    queries,
    hook,
    inbox: useSaveErrorsStore(),
  };
}

beforeEach(() => {
  http.GET.mockReset();
  http.POST.mockReset();
  http.PUT.mockReset();
  http.DELETE.mockReset();
});

describe('useCommunityList', () => {
  const answerWith = (id: string) =>
    ({
      data: { data: [person(id)], hasMore: false },
      response: ok,
    }) as const satisfies Answer;
  const never = (): Promise<Answer> => new Promise(() => undefined);

  it('keeps the rows on screen while the same list is asked again or in another order', async () => {
    http.GET.mockResolvedValueOnce(answerWith('a')).mockImplementation(never);

    const sort = ref<'last_seen' | 'name'>('last_seen');
    const { hook } = mount(() => useCommunityList(channel, 'all', '', sort));
    const shown = () => hook.data.value?.pages[0]?.rows.map((row) => row.id);

    await settle();
    void hook.refetch();
    await settle();
    expect(shown()).toEqual(['a']);
    expect(hook.isRefetching.value).toBe(true);

    sort.value = 'name';
    await settle();
    expect(shown()).toEqual(['a']);
    expect(hook.isPending.value).toBe(false);
    expect(hook.isRefetching.value).toBe(true);
  });

  // The order change comes first on purpose: rows that are already kept once must not be carried on.
  it('never shows the rows of one channel after a switch to another', async () => {
    http.GET.mockResolvedValueOnce(answerWith('a')).mockImplementation(never);

    const channelId = ref('c1');
    const sort = ref<'last_seen' | 'name'>('last_seen');
    const { hook } = mount(() => useCommunityList(channelId, 'all', '', sort));

    await settle();
    sort.value = 'name';
    await settle();
    expect(hook.isPlaceholderData.value).toBe(true);

    channelId.value = 'c2';
    await settle();
    expect(hook.data.value).toBeUndefined();
    expect(hook.isPending.value).toBe(true);
  });

  it('asks for the moderator role on the Moderators tab and omits role on All', async () => {
    http.GET.mockResolvedValue({
      data: {
        data: [person('a')],
        hasMore: false,
        total: 1,
      },
      response: ok,
    });

    const role = ref('moderator');
    const { hook } = mount(() => useCommunityList(channel, role, ref('')));

    await settle();
    expect((http.GET.mock.calls[0] as Call)[1].params?.query?.role).toBe('moderator');

    role.value = 'all';
    await settle();
    const last = http.GET.mock.calls[http.GET.mock.calls.length - 1] as Call;

    expect(last[1].params?.query).not.toHaveProperty('role');
    expect(hook.data.value?.pages[0]?.rows.map((r) => r.id)).toEqual(['a']);
  });

  it('appends the next page while hasMore is true and stops after the last one', async () => {
    http.GET.mockResolvedValueOnce({
      data: {
        data: [person('a')],
        hasMore: true,
        nextPage: 2,
        total: 2,
      },
      response: ok,
    });

    http.GET.mockResolvedValueOnce({
      data: {
        data: [person('b')],
        hasMore: false,
        nextPage: null,
        total: 2,
      },
      response: ok,
    });

    const { hook } = mount(() => useCommunityList(channel, ref('all'), ref('')));

    await settle();
    expect(hook.hasNextPage.value).toBe(true);

    await hook.fetchNextPage();
    await settle();
    expect((http.GET.mock.calls[1] as Call)[1].params?.query?.Page).toBe(2);
    expect(hook.data.value?.pages.flatMap((p) => p.rows.map((r) => r.id))).toEqual(['a', 'b']);
    expect(hook.data.value?.pages[0]?.total).toBe(2);
    expect(hook.hasNextPage.value).toBe(false);
  });

  it('asks the bot to sort by name and keeps each sort in its own cache entry', async () => {
    http.GET.mockResolvedValue({ data: { data: [person('a')], hasMore: false }, response: ok });

    const sort = ref<'last_seen' | 'name'>('last_seen');

    mount(() => useCommunityList(channel, ref('regular'), ref(''), sort));
    await settle();
    expect((http.GET.mock.calls[0] as Call)[1].params?.query).not.toHaveProperty('Sort');

    sort.value = 'name';
    await settle();
    const last = http.GET.mock.calls[http.GET.mock.calls.length - 1] as Call;

    expect(last[1].params?.query?.Sort).toBe('name');

    expect(communityListKey(channel, 'regular', '', 'name')).not.toEqual(
      communityListKey(channel, 'regular', ''),
    );
  });

  it('pages the Subscribers tab by the cursor Twitch handed back, and keeps the gifter', async () => {
    http.GET.mockResolvedValueOnce({
      data: {
        data: [{
          ...person('s1'),
          gifted: true,
          gifter: 'Kana',
        }],
        hasMore: true,
        nextPage: 2,
        nextCursor: 'cur-1',
        total: 2,
      },
      response: ok,
    });

    http.GET.mockResolvedValueOnce({
      data: {
        data: [person('s2')],
        hasMore: false,
        total: 2,
      },
      response: ok,
    });

    const { hook } = mount(() => useCommunityList(channel, ref('subscriber'), ref('')));

    await settle();
    expect((http.GET.mock.calls[0] as Call)[1].params?.query).not.toHaveProperty('cursor');

    await hook.fetchNextPage();
    await settle();
    expect((http.GET.mock.calls[1] as Call)[1].params?.query?.cursor).toBe('cur-1');
    expect(hook.data.value?.pages[0]?.rows[0]).toMatchObject({ gifted: true, gifter: 'Kana' });
  });

  it('sends the search text and a refusal becomes an error state, not an empty list', async () => {
    http.GET.mockResolvedValue({
      error: { status: 'error' },
      response: { ok: false, status: 403 },
    });

    const { hook } = mount(() => useCommunityList(channel, ref('all'), ref('ste')));

    await settle();
    expect((http.GET.mock.calls[0] as Call)[1].params?.query?.Search).toBe('ste');
    expect(hook.isError.value).toBe(true);
    expect(hook.error.value?.message).toBe('community list 403');
    expect(hook.data.value).toBeUndefined();
  });
});

describe('useViewerProfile', () => {
  const summary = {
    identity: {
      userId: 'g1',
      twitchUserId: 't1',
      username: 'x',
      displayName: 'X',
      profileImageUrl: null,
      pronoun: null,
      altPronoun: null,
      communityStanding: null,
      subTier: null,
      managementRole: null,
      memberSinceUtc: null,
      firstSeenUtc: null,
    },
    trust: {
      trustScore: 91,
      heatScore: 7,
      computedAt: '2026-01-01T00:00:00Z',
    },
    moderationHistory: {
      timeoutCount: 2,
      banCount: 0,
      warningCount: 1,
      messagesDeletedCount: 3,
      lastActionAt: null,
      lastActionType: null,
    },
    activity: null,
    streak: null,
  };

  it('reads the profile by the internal id with the standing the moderator profile shows', async () => {
    http.GET.mockResolvedValue({ data: { data: summary }, response: ok });
    const { hook } = mount(() => useViewerProfile(channel, 'g1'));

    await settle();
    expect((http.GET.mock.calls[0] as Call)[1].params?.path?.userId).toBe('g1');
    expect(hook.data.value?.moderationHistory?.timeoutCount).toBe(2);
    expect(hook.data.value).toEqual(summary);
  });

  it('does not call the profile endpoint when the person has no internal id', async () => {
    const { hook } = mount(() => useViewerProfile(channel, null));

    await settle();
    expect(http.GET).not.toHaveBeenCalled();
    expect(hook.fetchStatus.value).toBe('idle');
  });

  it('a refusal is an error state', async () => {
    http.GET.mockResolvedValue({ error: {}, response: { ok: false, status: 403 } });
    const { hook } = mount(() => useViewerProfile(channel, 'g1'));

    await settle();
    expect(hook.error.value?.message).toBe('viewer profile 403');
  });
});

describe('notes', () => {
  const note = {
    id: 1,
    subjectUserId: 't1',
    content: 'first',
    pinned: false,
    authorName: 'mod',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
  } as const satisfies UserNote;

  it('lists the notes for the id and the platform it belongs to', async () => {
    http.GET.mockResolvedValue({ data: { data: [note] }, response: ok });
    const { hook } = mount(() => useUserNotes(channel, viewer));

    await settle();

    expect((http.GET.mock.calls[0] as Call)[1].params).toMatchObject({
      path: { userId: 't1' },
      query: { platform: 'twitch' },
    });

    expect(hook.data.value).toEqual([note]);
  });

  it('posts {content, pinned}, shows the note at once, then holds the list the bot returns', async () => {
    const saved = {
      ...note,
      id: 2,
      content: 'new note',
      pinned: true,
    } as const satisfies UserNote;

    http.GET.mockResolvedValueOnce({ data: { data: [note] }, response: ok });
    http.GET.mockResolvedValueOnce({ data: { data: [saved, note] }, response: ok });
    let release!: () => void;

    http.POST.mockReturnValue(
      new Promise<Answer>((done) => {
        release = (): void => done({ data: { data: saved }, response: ok });
      }),
    );

    const { queries, hook } = mount(() => ({
      list: useUserNotes(channel, viewer),
      add: useAddNote(channel),
    }));

    await settle();

    const done: Promise<unknown> = hook.add.mutateAsync({
      person: viewer,
      name: 'Viewer',
      content: 'new note',
      pinned: true,
    });

    await vi.waitFor(() =>
      expect((queries.getQueryData(userNotesKey(channel, viewer)) as UserNote[])[0]?.content).toBe(
        'new note',
      ),
    );

    expect((queries.getQueryData(userNotesKey(channel, viewer)) as UserNote[])[0]?.id).toBeLessThan(
      0,
    );

    // Without it the new note says "Platform not known" until the bot answers.
    expect(
      (queries.getQueryData(userNotesKey(channel, viewer)) as UserNote[])[0]?.platform,
    ).toBe(viewer.platform);

    release();
    await done;
    await settle();

    const call = http.POST.mock.calls[0] as Call;

    expect(call[0]).toContain('/moderation/users/{userId}/notes');
    expect(call[1].body).toEqual({ content: 'new note', pinned: true });

    expect(
      (queries.getQueryData(userNotesKey(channel, viewer)) as UserNote[]).map((n) => n.id),
    ).toEqual([2, 1]);
  });

  it('a refused note rolls back and reaches the error inbox', async () => {
    http.GET.mockResolvedValue({ data: { data: [note] }, response: ok });
    http.POST.mockResolvedValue({ error: {}, response: { ok: false, status: 403 } });
    const { queries, hook, inbox } = mount(() => ({
      list: useUserNotes(channel, viewer),
      add: useAddNote(channel),
    }));

    await settle();

    await expect(
      hook.add.mutateAsync({
        person: viewer,
        name: 'Viewer',
        content: 'x',
        pinned: false,
      }),
    ).rejects.toThrow('add note 403');

    expect(queries.getQueryData(userNotesKey(channel, viewer))).toEqual([note]);
    expect(inbox.items).toHaveLength(1);
    expect(inbox.items[0]?.what).toEqual({ key: 'addUserNote', params: { name: 'Viewer' } });
  });
});

describe('actions', () => {
  it('shoutout posts the Twitch id and returns the path the bot took', async () => {
    http.POST.mockResolvedValue({
      data: { data: { path: 'helix' } },
      response: { ok: true, status: 202 },
    });

    const { hook } = mount(() => useShoutout(channel));
    const path: string = await hook.mutateAsync({ targetTwitchUserId: 't1' });

    expect((http.POST.mock.calls[0] as Call)[0]).toContain('/moderation/shoutout');
    expect((http.POST.mock.calls[0] as Call)[1].body).toEqual({ targetTwitchUserId: 't1' });
    expect(path).toBe('helix');
  });

  it('every shoutout path has its own text in English and Dutch', () => {
    const paths = ['sent', 'queued', 'already_queued', 'already_announced', 'announce_only'];

    const names = paths.map((path) => shoutoutOutcomeKey(path).split('.').at(-1));
    const english = new Map(Object.entries(en.profile.shoutout.outcome));
    const dutch = new Map(Object.entries(nl.profile.shoutout.outcome));
    const englishTexts = new Set(names.map((name) => english.get(name ?? '')));
    const dutchTexts = new Set(names.map((name) => dutch.get(name ?? '')));

    expect(englishTexts.size).toBe(paths.length);
    expect(englishTexts.has(undefined)).toBe(false);
    expect(dutchTexts.size).toBe(paths.length);
    expect(dutchTexts.has(undefined)).toBe(false);
  });

  it('timeout 10m sends action timeout with 600 seconds', async () => {
    http.POST.mockResolvedValue({ data: { data: { success: true, message: null } }, response: ok });
    const { hook } = mount(() => useTimeout(channel));

    await hook.mutateAsync({ person: viewer, durationSeconds: 600 });
    expect((http.POST.mock.calls[0] as Call)[0]).toContain('/moderation/actions');

    expect((http.POST.mock.calls[0] as Call)[1].body).toEqual({
      action: 'timeout',
      targetUserId: 't1',
      durationSeconds: 600,
    });
  });

  it('a timeout the bot reports as unsuccessful is an error carrying its message', async () => {
    http.POST.mockResolvedValue({
      data: { data: { success: false, message: 'not a moderator' } },
      response: ok,
    });

    const { hook } = mount(() => useTimeout(channel));

    await expect(hook.mutateAsync({ person: viewer, durationSeconds: 60 })).rejects.toThrow(
      'not a moderator',
    );
  });

  it('unban sends the Twitch id with scope this_channel', async () => {
    http.POST.mockResolvedValue({ data: { data: {} }, response: ok });
    const { hook } = mount(() => useUnban(channel));

    await hook.mutateAsync({ person: viewer });
    expect((http.POST.mock.calls[0] as Call)[0]).toContain('/moderation/actions/unban');

    expect((http.POST.mock.calls[0] as Call)[1].body).toEqual({
      targetTwitchUserId: 't1',
      scope: 'this_channel',
    });
  });

  it('lifting a ban calls DELETE on the member ban path, and a refusal throws', async () => {
    http.DELETE.mockResolvedValueOnce({ response: { ok: true, status: 204 } });
    const { hook } = mount(() => useLiftBan(channel));

    await hook.mutateAsync({ person: viewer });
    const call = http.DELETE.mock.calls[0] as Call;

    expect(call[0]).toContain('/community/{userId}/ban');
    expect(call[1].params?.path?.userId).toBe('t1');

    http.DELETE.mockResolvedValueOnce({ error: {}, response: { ok: false, status: 403 } });
    await expect(hook.mutateAsync({ person: viewer })).rejects.toThrow('lift ban 403');
  });

  it('a moderation action marks the member, the profiles and the lists stale', async () => {
    http.POST.mockResolvedValue({ data: { data: { success: true, message: null } }, response: ok });
    const { queries, hook } = mount(() => useTimeout(channel));

    queries.setQueryData(communityListKey(channel, 'all', ''), { pages: [], pageParams: [] });
    queries.setQueryData(viewerProfileKey(channel, 'g1'), {});
    await hook.mutateAsync({ person: viewer, durationSeconds: 60 });
    expect(queries.getQueryState(communityListKey(channel, 'all', ''))?.isInvalidated).toBe(true);
    expect(queries.getQueryState(viewerProfileKey(channel, 'g1'))?.isInvalidated).toBe(true);
  });
});
