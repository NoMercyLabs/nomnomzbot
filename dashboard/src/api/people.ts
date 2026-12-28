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

import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
  type InfiniteData,
  type QueryClient,
  type UseInfiniteQueryReturnType,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';
import type { SortDirection } from '@/composables/useTableSort';
import { numberOrNull } from '@/lib/number';
import { personKey, type PersonRef } from '@/lib/person';

import { keepChannelRows } from './channelQuery';
import { memberKey, type CommunityRow } from './community';
import { client } from './client';
import { failed, refused } from './errors';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type { CommunityRow };
export type UserNote = components['schemas']['UserNote'];
// The whole profile, with the trust and heat scores: the standing block of the profile shows the behavior standing.
export type PersonProfile = components['schemas']['ViewerProfileSummary'];

export type CommunityPage = {
  rows: CommunityRow[];
  hasMore: boolean;
  nextPage: number | null;
  // Only a list Twitch still pages itself (followers) hands back a cursor; every tab pages by number.
  nextCursor: string | null;
  total: number | null;
};

export type CommunitySort = 'last_seen' | 'name';

// The direction the bot uses when none is sent: the newest seen first, and A to Z.
const NATURAL = { last_seen: 'desc', name: 'asc' } as const satisfies Record<CommunitySort, SortDirection>;

type PageParam = { page: number; cursor: string | null };

const version = '1';
const pageSize = 50;
const firstPage = { page: 1, cursor: null } as const satisfies PageParam;

// Prefix keys let one invalidation reach every role and search of a channel (the realtime layer does that).
export const communityListsKey = (channelId: string | null): KeyParts => [
  'community',
  channelId,
  'list',
];

export const communityListKey = (
  channelId: string | null,
  role: string,
  search: string,
  sort: CommunitySort = 'last_seen',
  direction: SortDirection = NATURAL[sort],
): KeyParts => [...communityListsKey(channelId), role, search, sort, direction];

export const viewerProfilesKey = (channelId: string | null): KeyParts => [
  'community',
  channelId,
  'profile',
];

export const viewerProfileKey = (channelId: string | null, userId: string | null): KeyParts => [
  ...viewerProfilesKey(channelId),
  userId,
];

export const userNotesKey = (channelId: string | null, person: PersonRef | null): KeyParts => [
  'community',
  channelId,
  'notes',
  personKey(person),
];

async function readPage(
  channelId: string,
  role: string,
  search: string,
  sort: CommunitySort,
  direction: SortDirection,
  { page, cursor }: PageParam,
): Promise<CommunityPage> {
  const text = search.trim();
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/community',
    {
      params: {
        path: { version, channelId },
        query: {
          Page: page,
          PageSize: pageSize,
          ...(role === 'all'
            ? {}
            : { role }),
          ...(text === ''
            ? {}
            : { Search: text }),
          ...(sort === 'name'
            ? { Sort: sort }
            : {}),
          ...(direction === NATURAL[sort]
            ? {}
            : { Order: direction }),
          ...(cursor === null
            ? {}
            : { cursor }),
        },
      },
    },
  );

  // A refusal is an error state, not an empty community.
  if (error !== undefined)
    throw failed('community list', response.status, error);

  return {
    rows: data?.data ?? [],
    hasMore: data?.hasMore ?? false,
    nextPage: numberOrNull(data?.nextPage),
    nextCursor: data?.nextCursor ?? null,
    total: numberOrNull(data?.total),
  };
}

function nextCommunityPage(last: CommunityPage, all: CommunityPage[]): PageParam | undefined {
  return last.hasMore
    ? {
        page: last.nextPage ?? all.length + 1,
        cursor: last.nextCursor,
      }
    : undefined;
}

// The first page of a tab, read the way the list reads it, for the intent prefetch.
export function communityListOptions(
  channelId: string,
  role: string,
  search: string,
  sort: CommunitySort = 'last_seen',
) {
  return {
    queryKey: communityListKey(channelId, role, search, sort),
    queryFn: ({ pageParam }: { pageParam: PageParam }): Promise<CommunityPage> =>
      readPage(channelId, role, search, sort, NATURAL[sort], pageParam),
    initialPageParam: firstPage,
    getNextPageParam: nextCommunityPage,
    pages: 1,
  };
}

// One tab of the People list: role is "all", "moderator", "vip", "subscriber", "regular" or "new". Pages are appended while the bot says there are more.
export function useCommunityList(
  channelId: MaybeRefOrGetter<string | null>,
  role: MaybeRefOrGetter<string>,
  search: MaybeRefOrGetter<string>,
  sort: MaybeRefOrGetter<CommunitySort> = 'last_seen',
  direction: MaybeRefOrGetter<SortDirection> = () => NATURAL[toValue(sort)],
): UseInfiniteQueryReturnType<InfiniteData<CommunityPage, PageParam>, Error> {
  return useInfiniteQuery({
    queryKey: computed(() =>
      communityListKey(
        toValue(channelId),
        toValue(role),
        toValue(search),
        toValue(sort),
        toValue(direction),
      ),
    ),
    queryFn: ({ pageParam }: { pageParam: PageParam }): Promise<CommunityPage> =>
      readPage(
        toValue(channelId) as string,
        toValue(role),
        toValue(search),
        toValue(sort),
        toValue(direction),
        pageParam,
      ),
    initialPageParam: firstPage,
    getNextPageParam: nextCommunityPage,
    enabled: computed(() => toValue(channelId) !== null),
    placeholderData: keepChannelRows(channelId),
  });
}

async function readProfile(channelId: string, userId: string): Promise<PersonProfile | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/community/{userId}/profile',
    {
      params: {
        path: {
          version,
          channelId,
          userId,
        },
      },
    },
  );

  if (error !== undefined)
    throw failed('viewer profile', response.status, error);

  const summary = data?.data;

  if (!summary)
    return null;

  return summary;
}

export function viewerProfileOptions(channelId: string, internalUserId: string) {
  return {
    queryKey: viewerProfileKey(channelId, internalUserId),
    queryFn: () => readProfile(channelId, internalUserId),
  } as const satisfies { queryKey: KeyParts; queryFn: () => Promise<PersonProfile | null> };
}

// The id is the internal Guid (CommunityRow.internalUserId). A person without one has no profile to read.
export function useViewerProfile(
  channelId: MaybeRefOrGetter<string | null>,
  internalUserId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<PersonProfile | null, Error> {
  return useQuery({
    queryKey: computed(() => viewerProfileKey(toValue(channelId), toValue(internalUserId))),
    queryFn: () => readProfile(toValue(channelId) as string, toValue(internalUserId) as string),
    enabled: computed(() => toValue(channelId) !== null && toValue(internalUserId) !== null),
  });
}

async function readNotes(channelId: string, person: PersonRef): Promise<UserNote[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/moderation/users/{userId}/notes',
    {
      params: {
        path: {
          version,
          channelId,
          userId: person.id,
        },
        query: { platform: person.platform },
      },
    },
  );

  if (error !== undefined)
    throw failed('user notes', response.status, error);

  return data?.data ?? [];
}

export function userNotesOptions(channelId: string, person: PersonRef) {
  return {
    queryKey: userNotesKey(channelId, person),
    queryFn: () => readNotes(channelId, person),
  } as const satisfies { queryKey: KeyParts; queryFn: () => Promise<UserNote[]> };
}

export function useUserNotes(
  channelId: MaybeRefOrGetter<string | null>,
  person: MaybeRefOrGetter<PersonRef | null>,
): UseQueryReturnType<UserNote[], Error> {
  return useQuery({
    queryKey: computed(() => userNotesKey(toValue(channelId), toValue(person))),
    queryFn: () => readNotes(toValue(channelId)!, toValue(person)!),
    enabled: computed(() => toValue(channelId) !== null && toValue(person) !== null),
  });
}

// `name` is what the person is called, for the words of a failed save.
export type NoteInput = {
  person: PersonRef;
  name: string;
  content: string;
  pinned: boolean;
};

// The note shows at once; a refused save takes it away again and reaches the error inbox.
export function useAddNote(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<UserNote[], Error, NoteInput, number> {
  return useOptimisticSave<UserNote[], NoteInput>({
    describe: ({ name }) => ({ key: 'addUserNote', params: { name } }),
    queryKey: ({ person }: NoteInput) => userNotesKey(toValue(channelId), person),
    mutationFn: async ({ person, content, pinned }: NoteInput): Promise<UserNote[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/users/{userId}/notes',
        {
          params: {
            path: {
              version,
              channelId: id,
              userId: person.id,
            },
            query: { platform: person.platform },
          },
          body: { content, pinned },
        },
      );

      if (error !== undefined)
        throw failed('add note', response.status, error);

      return readNotes(id, person);
    },
    apply: (
      current: UserNote[] | undefined,
      { person, content, pinned }: NoteInput,
    ): UserNote[] => {
      const now = new Date().toISOString();
      const pending = {
        id: -Date.now(),
        subjectUserId: person.id,
        platform: person.platform,
        content,
        pinned,
        authorName: null,
        createdAt: now,
        updatedAt: now,
      } as const satisfies UserNote;

      return [pending, ...(current ?? [])];
    },
  });
}

export type NoteChange = NoteInput & { noteId: number };

// Any moderator with the note right may edit a note, as on the server; the change shows at once.
export function useEditNote(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<UserNote[], Error, NoteChange, number> {
  return useOptimisticSave<UserNote[], NoteChange>({
    describe: ({ name }) => ({ key: 'editUserNote', params: { name } }),
    queryKey: ({ person }: NoteChange) => userNotesKey(toValue(channelId), person),
    mutationFn: async ({ person, noteId, content, pinned }: NoteChange): Promise<UserNote[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/moderation/notes/{noteId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              noteId,
            },
          },
          body: { content, pinned },
        },
      );

      if (error !== undefined)
        throw failed('edit note', response.status, error);

      return readNotes(id, person);
    },
    apply: (current: UserNote[] | undefined, { noteId, content, pinned }: NoteChange): UserNote[] =>
      (current ?? []).map((note) =>
        Number(note.id) === noteId
          ? {
              ...note,
              content,
              pinned,
            }
          : note,
      ),
  });
}

export type NoteRemoval = {
  person: PersonRef;
  name: string;
  noteId: number;
};

export function useDeleteNote(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<UserNote[], Error, NoteRemoval, number> {
  return useOptimisticSave<UserNote[], NoteRemoval>({
    describe: ({ name }) => ({ key: 'deleteUserNote', params: { name } }),
    queryKey: ({ person }: NoteRemoval) => userNotesKey(toValue(channelId), person),
    mutationFn: async ({ person, noteId }: NoteRemoval): Promise<UserNote[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/moderation/notes/{noteId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              noteId,
            },
          },
        },
      );

      if (error !== undefined)
        throw failed('delete note', response.status, error);

      return readNotes(id, person);
    },
    apply: (current: UserNote[] | undefined, { noteId }: NoteRemoval): UserNote[] =>
      (current ?? []).filter((note) => Number(note.id) !== noteId),
  });
}

// A moderation action changes the person's record, profile and place in every list.
export function personChanged(queries: QueryClient, channelId: string, person: PersonRef): void {
  void queries.invalidateQueries({ queryKey: memberKey(channelId, person) });
  void queries.invalidateQueries({ queryKey: viewerProfilesKey(channelId) });
  void queries.invalidateQueries({ queryKey: communityListsKey(channelId) });
}

export type ShoutoutInput = { targetTwitchUserId: string };

const shoutoutOutcomeKeys = new Map<string, string>([
  ['sent', 'profile.shoutout.outcome.sent'],
  ['queued', 'profile.shoutout.outcome.queued'],
  ['already_queued', 'profile.shoutout.outcome.alreadyQueued'],
  ['already_announced', 'profile.shoutout.outcome.alreadyAnnounced'],
  ['announce_only', 'profile.shoutout.outcome.announceOnly'],
]);

// The one message per path, shared by every button that sends a shoutout.
export function shoutoutOutcomeKey(path: string): string {
  return shoutoutOutcomeKeys.get(path) ?? 'profile.shoutout.outcome.sent';
}

// Resolves to the path the bot took, so the page can say how the shoutout went out.
export function useShoutout(channelId: MaybeRefOrGetter<string | null>) {
  return useMutation({
    mutationFn: async (input: ShoutoutInput): Promise<string> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/shoutout',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: input,
        },
      );

      if (error !== undefined)
        throw failed('shoutout', response.status, error);

      return data?.data?.path ?? '';
    },
  });
}

export type TimeoutInput = {
  person: PersonRef;
  durationSeconds: number;
  reason?: string;
};

export function useTimeout(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ person, durationSeconds, reason }: TimeoutInput): Promise<void> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/actions',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: {
            action: 'timeout',
            targetUserId: person.id,
            durationSeconds,
            ...(reason === undefined
              ? {}
              : { reason }),
          },
        },
      );

      if (error !== undefined)
        throw failed('timeout', response.status, error);

      // The bot can answer 200 and still refuse; its message says why.
      if (data?.data?.success === false)
        throw refused('timeout refused', data.data.message);
    },
    onSuccess: (_data: void, { person }: TimeoutInput) =>
      personChanged(queries, toValue(channelId) as string, person),
  });
}

export type WarnInput = { person: PersonRef; reason: string };

// Twitch Warn Chat User, signed by the caller; the person must accept it before they chat again.
export function useWarn(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ person, reason }: WarnInput): Promise<void> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/warn',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { targetUserId: person.id, reason },
        },
      );

      if (error !== undefined)
        throw failed('warn', response.status, error);

      if (data?.data?.success === false)
        throw refused('warn refused', data.data.message);
    },
    onSuccess: (_data: void, { person }: WarnInput) => {
      const channel = toValue(channelId) as string;

      personChanged(queries, channel, person);
      // The history is keyed by the internal id, which this call does not know.
      void queries.invalidateQueries({ queryKey: ['moderation', channel, 'history'] });
    },
  });
}

export type PersonInput = { person: PersonRef };

// Lifts a timeout (or a ban) in this channel.
export function useUnban(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ person }: PersonInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/actions/unban',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: { targetTwitchUserId: person.id, scope: 'this_channel' },
        },
      );

      if (error !== undefined)
        throw failed('unban', response.status, error);
    },
    onSuccess: (_data: void, { person }: PersonInput) =>
      personChanged(queries, toValue(channelId) as string, person),
  });
}

// Undo for a ban made through useBanMember: the same member path with DELETE.
export function useLiftBan(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ person }: PersonInput): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/community/{userId}/ban',
        {
          params: {
            path: {
              version,
              channelId: toValue(channelId) as string,
              userId: person.id,
            },
          },
        },
      );

      if (error !== undefined)
        throw failed('lift ban', response.status, error);
    },
    onSuccess: (_data: void, { person }: PersonInput) =>
      personChanged(queries, toValue(channelId) as string, person),
  });
}
