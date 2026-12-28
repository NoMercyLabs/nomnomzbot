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
  useQuery,
  useMutation,
  useQueryClient,
  type UseMutationReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { useOptimisticSave } from '@/composables/useOptimisticSave';

import { channelOptions } from './channelQuery';
import { client } from './client';
import { failed } from './errors';
import type { components } from './schema';
import { rowName, type KeyParts } from '@/lib/array';

export type MusicQueue = components['schemas']['MusicQueue'];
export type QueueItem = components['schemas']['QueueItem'];
export type NowPlaying = components['schemas']['NowPlaying'];
export type MusicConfig = components['schemas']['MusicConfig'];
export type MusicConfigChange = components['schemas']['UpdateMusicConfig'];
export type BlockedTrack = components['schemas']['BlockedTrack'];
export type BlockTrack = components['schemas']['BlockTrackRequest'];

const version = '1';
const blockedPageSize = 100;

// The realtime layer writes into the queue entry, so the keys are part of the module's surface.
export const musicQueueKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-queue',
];

export const musicConfigKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-config',
];

export const blockedTracksKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-blocked-tracks',
];

function channelQuery<T>(
  channelId: MaybeRefOrGetter<string | null>,
  key: (channelId: string | null) => KeyParts,
  fetch: (channelId: string) => Promise<T>,
): UseQueryReturnType<T, Error> {
  return useQuery({
    queryKey: computed(() => key(toValue(channelId))),
    queryFn: () => fetch(toValue(channelId) as string),
    enabled: computed(() => toValue(channelId) !== null),
  });
}

async function readQueue(channelId: string): Promise<MusicQueue> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/queue',
    {
      params: { path: { version, channelId } },
    },
  );

  if (error !== undefined)
    throw failed('music queue', response.status, error);

  // The bot owns every default, so an answer without a queue is a failure, not an empty queue.
  if (data?.data == null)
    throw failed('music queue', response.status);

  return data.data;
}

async function readBlocked(channelId: string): Promise<BlockedTrack[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/blocked-tracks',
    {
      params: { path: { version, channelId }, query: { PageSize: blockedPageSize } },
    },
  );

  if (error !== undefined)
    throw failed('blocked tracks', response.status, error);

  return data?.data ?? [];
}

export function useMusicQueue(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<MusicQueue, Error> {
  return channelQuery(channelId, musicQueueKey, readQueue);
}

export function useMusicConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<MusicConfig | null, Error> {
  return channelQuery(channelId, musicConfigKey, readConfig);
}

async function readConfig(id: string): Promise<MusicConfig | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/config',
    {
      params: { path: { version, channelId: id } },
    },
  );

  if (error !== undefined)
    throw failed('music config', response.status, error);

  return data?.data ?? null;
}

export const musicDefaultsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-config-defaults',
];

async function readDefaults(id: string): Promise<MusicConfig | null> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/config/defaults',
    {
      params: { path: { version, channelId: id } },
    },
  );

  if (error !== undefined)
    throw failed('music config', response.status, error);

  return data?.data ?? null;
}

// The config a channel with nothing saved resolves to, read from the bot so the reset never carries its own copy.
export function useMusicDefaults(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<MusicConfig | null, Error> {
  return channelQuery(channelId, musicDefaultsKey, readDefaults);
}

// The request rules a reset writes back. The on/off switches and the banger playlist are the channel's own setup.
export function rulesOf(defaults: MusicConfig) {
  return {
    preferredProvider: defaults.preferredProvider,
    maxQueueSize: defaults.maxQueueSize,
    maxRequestsPerUser: defaults.maxRequestsPerUser,
    maxSongSeconds: defaults.maxSongSeconds,
    allowExplicit: defaults.allowExplicit,
    perStreamLimit: defaults.perStreamLimit,
    removeAfterAwayMinutes: defaults.removeAfterAwayMinutes,
    youTubeMusicCategoryOnly: defaults.youTubeMusicCategoryOnly,
    allowYouTube: defaults.allowYouTube,
    allowSpotify: defaults.allowSpotify,
    maxRequestsPerRole: defaults.maxRequestsPerRole,
  } as const satisfies MusicConfigChange;
}

export const musicQueueOptions = (id: string) => channelOptions(musicQueueKey, readQueue, id);
export const musicConfigOptions = (id: string) => channelOptions(musicConfigKey, readConfig, id);

export const blockedTracksOptions = (id: string) =>
  channelOptions(blockedTracksKey, readBlocked, id);

export function useBlockedTracks(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<BlockedTrack[], Error> {
  return channelQuery(channelId, blockedTracksKey, readBlocked);
}

type QueueMutation = UseMutationReturnType<MusicQueue, Error, void, number>;
type RowMutation<TInput = QueuedSong> = UseMutationReturnType<
  MusicQueue,
  Error,
  TInput,
  number
>;

// The song a person clicked. The code names it wherever it is by now; a request from before codes has a
// blank code and is found by its position.
export type QueuedSong = {
  code: string;
  position: number;
  title: string;
};

function indexOfSong(rows: QueueItem[], { code, position }: QueuedSong): number {
  return rows.findIndex((item) =>
    code === ''
      ? item.position === position
      : item.code === code);
}

function songParams(channelId: string, { code, position }: QueuedSong) {
  const query = code === ''
    ? {}
    : { code };

  return {
    path: {
      version,
      channelId,
      position,
    },
    query,
  };
}

// Rows keep the position numbers the bot handed out, in order, so the next call names the row on screen.
function renumbered(original: QueueItem[], rows: QueueItem[]): QueueItem[] {
  return rows.map((row, index) => ({
    ...row,
    position: original[index]?.position ?? row.position,
    number: original[index]?.number ?? row.number,
  }) as const satisfies QueueItem);
}

function withPlayer(current: MusicQueue | undefined, change: Partial<NowPlaying>) {
  if (current === undefined)
    return undefined;

  // The bot leaves nowPlaying out while nothing plays; a change then has no song to show.
  return {
    ...current,
    nowPlaying: current.nowPlaying && { ...current.nowPlaying, ...change },
  } as const satisfies MusicQueue;
}

type PlayerAnswer = {
  error?: Parameters<typeof failed>[2];
  response: Response;
};

type PlayerControl<TInput> = {
  // The words of the action in the error inbox.
  key: string;
  send: (channelId: string, input: TInput) => Promise<PlayerAnswer>;
  // What the card shows at once, before the player confirms it. The next song is not known, so a skip shows nothing.
  shows: (input: TInput) => Partial<NowPlaying>;
};

function playerControl<TInput>(
  channelId: MaybeRefOrGetter<string | null>,
  control: PlayerControl<TInput>,
): RowMutation<TInput> {
  return useOptimisticSave<MusicQueue, TInput>({
    describe: () => ({ key: control.key }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async (input: TInput): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await control.send(id, input);

      if (error !== undefined)
        throw failed('music control', response.status, error);

      return readQueue(id);
    },
    apply: (current: MusicQueue | undefined, input: TInput) =>
      withPlayer(current, control.shows(input)),
  });
}

function playerParams(channelId: string) {
  return { path: { version, channelId } } as const;
}

export function usePauseMusic(channelId: MaybeRefOrGetter<string | null>): QueueMutation {
  return playerControl<void>(channelId, {
    key: 'pauseSong',
    send: (id) => client.POST(
      '/api/v{version}/channels/{channelId}/music/pause',
      { params: playerParams(id) },
    ),
    shows: () => ({ isPlaying: false }),
  });
}

export function useResumeMusic(channelId: MaybeRefOrGetter<string | null>): QueueMutation {
  return playerControl<void>(channelId, {
    key: 'resumeSong',
    send: (id) => client.POST(
      '/api/v{version}/channels/{channelId}/music/resume',
      { params: playerParams(id) },
    ),
    shows: () => ({ isPlaying: true }),
  });
}

export function usePreviousMusic(channelId: MaybeRefOrGetter<string | null>): QueueMutation {
  return playerControl<void>(channelId, {
    key: 'previousSong',
    send: (id) => client.POST(
      '/api/v{version}/channels/{channelId}/music/previous',
      { params: playerParams(id) },
    ),
    shows: () => ({}),
  });
}

export function useSeekMusic(channelId: MaybeRefOrGetter<string | null>): RowMutation<number> {
  return playerControl<number>(channelId, {
    key: 'seekSong',
    send: (id, positionMs) => client.POST(
      '/api/v{version}/channels/{channelId}/music/seek',
      { params: playerParams(id), body: { positionMs } },
    ),
    shows: (progressMs) => ({ progressMs }),
  });
}

export function useShuffleMusic(channelId: MaybeRefOrGetter<string | null>): RowMutation<boolean> {
  return playerControl<boolean>(channelId, {
    key: 'shuffleSongs',
    send: (id, enabled) => client.PATCH(
      '/api/v{version}/channels/{channelId}/music/shuffle',
      { params: playerParams(id), body: { enabled } },
    ),
    shows: (shuffleState) => ({ shuffleState }),
  });
}

export function useRepeatMusic(channelId: MaybeRefOrGetter<string | null>): RowMutation<string> {
  return playerControl<string>(channelId, {
    key: 'repeatSongs',
    send: (id, mode) => client.PATCH(
      '/api/v{version}/channels/{channelId}/music/repeat',
      { params: playerParams(id), body: { mode } },
    ),
    shows: (repeatState) => ({ repeatState }),
  });
}

export function useMusicVolume(channelId: MaybeRefOrGetter<string | null>): RowMutation<number> {
  return playerControl<number>(channelId, {
    key: 'musicVolume',
    send: (id, percent) => client.PUT(
      '/api/v{version}/channels/{channelId}/music/volume',
      { params: playerParams(id), body: { percent } },
    ),
    shows: (volume) => ({ volume }),
  });
}

// Closing or opening the queue flips the badge at once; a refused change puts it back and reaches the error inbox.
export function useSetRequestsOpen(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<MusicQueue, Error, { open: boolean }, number> {
  return useOptimisticSave<MusicQueue, { open: boolean }>({
    describe: ({ open }) => ({ key: open
      ? 'openRequests'
      : 'closeRequests' }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async ({ open }: { open: boolean }): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/music/queue/requests-open',
        {
          params: { path: { version, channelId: id } },
          body: { open },
        },
      );

      if (error !== undefined)
        throw failed('song requests', response.status, error);

      return readQueue(id);
    },
    apply: (current: MusicQueue | undefined, { open }: { open: boolean }) =>
      current === undefined
        ? undefined
        : { ...current, requestsOpen: open },
  });
}

// A skip changes the track only when the bot answers, so nothing moves before then.
export function useSkipMusic(channelId: MaybeRefOrGetter<string | null>): QueueMutation {
  return playerControl<void>(channelId, {
    key: 'skipSong',
    send: (id) => client.POST(
      '/api/v{version}/channels/{channelId}/music/skip',
      { params: playerParams(id) },
    ),
    shows: () => ({}),
  });
}

export function usePromoteQueueItem(channelId: MaybeRefOrGetter<string | null>): RowMutation {
  return useOptimisticSave<MusicQueue, QueuedSong>({
    describe: ({ title }) => ({ key: 'promoteQueueItem', params: { title } }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async (song: QueuedSong): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/queue/{position}/promote',
        { params: songParams(id, song) },
      );

      if (error !== undefined)
        throw failed('promote', response.status, error);

      return readQueue(id);
    },
    apply: (current: MusicQueue | undefined, song: QueuedSong) => {
      if (current === undefined)
        return undefined;

      const from = indexOfSong(current.queue, song);
      const moved = current.queue[from];

      if (moved === undefined)
        return current;

      const rest = current.queue.filter((_, index) => index !== from);

      return {
        ...current,
        queue: renumbered(current.queue, [moved, ...rest]),
      } as const satisfies MusicQueue;
    },
  });
}

export type QueueMove = QueuedSong & { toPosition: number };

// A dragged song lands exactly where it was dropped; the bot keeps the fair-queue rules for later requests.
export function useMoveQueueItem(
  channelId: MaybeRefOrGetter<string | null>,
): RowMutation<QueueMove> {
  return useOptimisticSave<MusicQueue, QueueMove>({
    describe: ({ title }) => ({ key: 'moveQueueItem', params: { title } }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async ({ toPosition, ...song }: QueueMove): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/queue/{position}/move',
        { params: songParams(id, song), body: { toPosition } },
      );

      if (error !== undefined)
        throw failed('move', response.status, error);

      return readQueue(id);
    },
    apply: (current: MusicQueue | undefined, { toPosition, ...song }: QueueMove) => {
      if (current === undefined)
        return current;

      const from = indexOfSong(current.queue, song);
      const to = current.queue.findIndex((item) => item.position === toPosition);

      if (from < 0 || to < 0)
        return current;

      const rows = current.queue.filter((_, index) => index !== from);

      rows.splice(to, 0, current.queue[from]!);

      return { ...current, queue: renumbered(current.queue, rows) } as const satisfies MusicQueue;
    },
  });
}

function leavesQueue(current: MusicQueue | undefined, song: QueuedSong) {
  if (current === undefined)
    return undefined;

  const from = indexOfSong(current.queue, song);
  const rest = current.queue.filter((_, index) => index !== from);

  return { ...current, queue: renumbered(current.queue, rest) } as const satisfies MusicQueue;
}

// A removed song leaves the queue at once; a refused remove puts it back and reaches the error inbox.
export function useRemoveQueueItem(channelId: MaybeRefOrGetter<string | null>): RowMutation {
  return useOptimisticSave<MusicQueue, QueuedSong>({
    describe: ({ title }) => ({ key: 'removeQueueItem', params: { title } }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async (song: QueuedSong): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/music/queue/{position}',
        { params: songParams(id, song) },
      );

      if (error !== undefined)
        throw failed('remove song', response.status, error);

      return readQueue(id);
    },
    apply: leavesQueue,
  });
}

export type RestoredSong = Pick<QueuedSong, 'code' | 'title'>;

// Puts a removed or banned song back and lifts the ban made with it. The bot knows its old place, so the
// row shows once the bot answers.
export function useRestoreQueueItem(
  channelId: MaybeRefOrGetter<string | null>,
): RowMutation<RestoredSong> {
  const queries = useQueryClient();

  return useOptimisticSave<MusicQueue, RestoredSong>({
    describe: ({ title }) => ({ key: 'restoreQueueItem', params: { title } }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async ({ code }: RestoredSong): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/queue/restore',
        {
          params: { path: { version, channelId: id } },
          body: { code },
        },
      );

      if (error !== undefined)
        throw failed('restore song', response.status, error);

      await queries.invalidateQueries({ queryKey: blockedTracksKey(id) });

      return readQueue(id);
    },
    apply: (current: MusicQueue | undefined): MusicQueue | undefined => current,
  });
}

export type RequesterRemoval = { name: string };

function withoutRequester(current: MusicQueue | undefined, name: string) {
  if (current === undefined)
    return undefined;

  const rest = current.queue.filter(
    (item): boolean => item.requestedBy?.toLowerCase() !== name.toLowerCase(),
  );

  return { ...current, queue: renumbered(current.queue, rest) } as const satisfies MusicQueue;
}

// Every queued song of one requester leaves at once; the playing track stays. A refusal puts them back.
export function useRemoveRequesterSongs(
  channelId: MaybeRefOrGetter<string | null>,
): RowMutation<RequesterRemoval> {
  return useOptimisticSave<MusicQueue, RequesterRemoval>({
    describe: ({ name }) => ({ key: 'removeRequesterSongs', params: { name } }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async ({ name }: RequesterRemoval): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/queue/remove-by-requester',
        {
          params: { path: { version, channelId: id } },
          body: { requestedBy: name },
        },
      );

      if (error !== undefined)
        throw failed('remove requester songs', response.status, error);

      return readQueue(id);
    },
    apply: (current: MusicQueue | undefined, { name }: RequesterRemoval): MusicQueue | undefined =>
      withoutRequester(current, name),
  });
}

// Banning a queued song takes it out of the queue and adds it to the blocked list.
export function useBanQueueItem(channelId: MaybeRefOrGetter<string | null>): RowMutation {
  const queries = useQueryClient();

  return useOptimisticSave<MusicQueue, QueuedSong>({
    describe: ({ title }) => ({ key: 'banQueueItem', params: { title } }),
    queryKey: () => musicQueueKey(toValue(channelId)),
    mutationFn: async (song: QueuedSong): Promise<MusicQueue> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/queue/{position}/ban',
        { params: songParams(id, song) },
      );

      if (error !== undefined)
        throw failed('ban song', response.status, error);

      await queries.invalidateQueries({ queryKey: blockedTracksKey(id) });

      return readQueue(id);
    },
    apply: leavesQueue,
  });
}

export function useBlockTrack(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<BlockedTrack[], Error, BlockTrack, number> {
  return useOptimisticSave<BlockedTrack[], BlockTrack>({
    describe: ({ title }) => ({ key: 'blockTrack', params: { title } }),
    queryKey: () => blockedTracksKey(toValue(channelId)),
    mutationFn: async (track: BlockTrack): Promise<BlockedTrack[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/blocked-tracks',
        {
          params: { path: { version, channelId: id } },
          body: track,
        },
      );

      if (error !== undefined)
        throw failed('block song', response.status, error);

      return readBlocked(id);
    },
    apply: (current: BlockedTrack[] | undefined, track: BlockTrack): BlockedTrack[] => [
      {
        id: `pending:${track.trackUri}`,
        provider: track.provider,
        trackUri: track.trackUri,
        title: track.title,
        reason: track.reason ?? null,
        blockedByUserId: track.blockedByUserId ?? null,
        createdAt: new Date().toISOString(),
      },
      ...(current ?? []),
    ],
  });
}

export function useUnblockTrack(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<BlockedTrack[], Error, { blockedTrackId: string }, number> {
  return useOptimisticSave<BlockedTrack[], { blockedTrackId: string }>({
    describe: ({ blockedTrackId }, tracks) => ({
      key: 'unblockTrack',
      params: { name: rowName(tracks, blockedTrackId, (track) => track.title) },
    }),
    queryKey: () => blockedTracksKey(toValue(channelId)),
    mutationFn: async ({ blockedTrackId }: { blockedTrackId: string }): Promise<BlockedTrack[]> => {
      const id = toValue(channelId) as string;
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/music/blocked-tracks/{blockedTrackId}',
        {
          params: {
            path: {
              version,
              channelId: id,
              blockedTrackId,
            },
          },
        },
      );

      if (error !== undefined)
        throw failed('unblock song', response.status, error);

      return readBlocked(id);
    },
    apply: (
      current: BlockedTrack[] | undefined,
      { blockedTrackId }: { blockedTrackId: string },
    ): BlockedTrack[] =>
      (current ?? []).filter((track) => track.id !== blockedTrackId),
  });
}

function definedOnly(change: MusicConfigChange): Partial<MusicConfig> {
  return Object.fromEntries(
    Object.entries(change).filter(([, value]) => value !== undefined && value !== null),
  ) as Partial<MusicConfig>;
}

// Only the changed fields travel in the PUT; the cache shows them at once and then holds what the bot returns.
export function useSaveMusicConfig(
  channelId: MaybeRefOrGetter<string | null>,
): UseMutationReturnType<MusicConfig | null, Error, MusicConfigChange, number> {
  return useOptimisticSave<MusicConfig | null, MusicConfigChange>({
    describe: () => ({ key: 'saveMusicSettings' }),
    queryKey: () => musicConfigKey(toValue(channelId)),
    mutationFn: async (change: MusicConfigChange): Promise<MusicConfig | null> => {
      const id = toValue(channelId) as string;
      const { data, error, response } = await client.PUT(
        '/api/v{version}/channels/{channelId}/music/config',
        {
          params: { path: { version, channelId: id } },
          body: change,
        },
      );

      if (error !== undefined)
        throw failed('save music config', response.status, error);

      return data?.data ?? null;
    },
    apply: (
      current: MusicConfig | null | undefined,
      change: MusicConfigChange,
    ) =>
      current
        ? { ...current, ...definedOnly(change) } as const satisfies MusicConfig
        : null,
  });
}

export type MusicPlaylist = components['schemas']['MusicPlaylist'];

const playlistLimit = 50;

export const musicPlaylistsKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-playlists',
];

async function readPlaylists(channelId: string): Promise<MusicPlaylist[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/playlists',
    {
      params: { path: { version, channelId }, query: { limit: playlistLimit } },
    },
  );

  if (error !== undefined)
    throw failed('music playlists', response.status, error);

  return data?.data ?? [];
}

// The playlists of the connected music account; the banger picker lists them.
export function useMusicPlaylists(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<MusicPlaylist[], Error> {
  return channelQuery(channelId, musicPlaylistsKey, readPlaylists);
}

export type MusicDevice = components['schemas']['MusicDevice'];

export const musicDevicesKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-devices',
];

async function readDevices(channelId: string): Promise<MusicDevice[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/devices',
    { params: { path: { version, channelId } } },
  );

  if (error !== undefined)
    throw failed('music devices', response.status, error);

  return data?.data ?? [];
}

// The playback devices of the connected music account; the Switch Playback Device button picks from them.
export function useMusicDevices(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<MusicDevice[], Error> {
  return channelQuery(channelId, musicDevicesKey, readDevices);
}

type DeviceTransfer = { deviceId: string; play: boolean };

// Moves Spotify to another device of the connected account. `play` starts it there; false keeps its state.
export function useTransferMusicDevice(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (body: DeviceTransfer): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/music/transfer',
        { params: { path: { version, channelId: toValue(channelId) as string } }, body },
      );

      if (error !== undefined)
        throw failed('music control', response.status, error);
    },
    onSettled: async (): Promise<void> => {
      const id = toValue(channelId);

      await Promise.all([
        queries.invalidateQueries({ queryKey: musicDevicesKey(id) }),
        queries.invalidateQueries({ queryKey: musicQueueKey(id) }),
      ]);
    },
  });
}

export type SongHistoryItem = components['schemas']['SongHistoryItem'];
export type TopRequester = components['schemas']['TopRequester'];

const historyLimit = 50;
const topRequesterLimit = 10;

// Both panels read the stored request rows, so the realtime layer marks them stale together.
export const musicHistoryKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-history',
];

export const musicTopRequestersKey = (channelId: string | null): KeyParts => [
  'channels',
  channelId,
  'music-top-requesters',
];

async function readHistory(channelId: string): Promise<SongHistoryItem[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/history',
    {
      params: { path: { version, channelId }, query: { limit: historyLimit } },
    },
  );

  if (error !== undefined)
    throw failed('music history', response.status, error);

  return data?.data ?? [];
}

async function readTopRequesters(channelId: string): Promise<TopRequester[]> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/music/top-requesters',
    {
      params: { path: { version, channelId }, query: { limit: topRequesterLimit } },
    },
  );

  if (error !== undefined)
    throw failed('top requesters', response.status, error);

  return data?.data ?? [];
}

export function useMusicHistory(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<SongHistoryItem[], Error> {
  return channelQuery(channelId, musicHistoryKey, readHistory);
}

export function useMusicTopRequesters(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<TopRequester[], Error> {
  return channelQuery(channelId, musicTopRequestersKey, readTopRequesters);
}

export const musicHistoryOptions = (id: string) => channelOptions(musicHistoryKey, readHistory, id);

export const musicTopRequestersOptions = (id: string) =>
  channelOptions(musicTopRequestersKey, readTopRequesters, id);
