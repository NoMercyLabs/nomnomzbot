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
  type QueryClient,
  type InfiniteData,
  type UseInfiniteQueryReturnType,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { merge } from '@/lib/array';
import { hasChatTwin } from '@/realtime/eventTwins';
import type { ChatMessagePayload, CommandOutcome } from '@/realtime/payloads';

import { confirmSent, isAwaitingCopy } from './chatSent';
import { storedLines } from './chatStored';
import { client } from './client';
import { failed, type ApiOperation } from './errors';
import type { components, paths } from './schema';
import type { KeyParts } from '@/lib/array';

// The live feed of one channel, oldest line first. The hub appends to it; the page seeds it from the history call.
export const chatKey = (channelId: string | null): KeyParts => ['channels', channelId, 'chat'];

export const chatLineLimit = 500;

// Why a line is no longer shown as normal: one message deleted, a person's lines purged, timed out or
// banned, or the whole chat cleared.
export type ChatLineRemoval = 'deleted' | 'purged' | 'timeout' | 'banned' | 'cleared';

// A timeout can last from 1 second to 14 days, so a timed-out line keeps its length.
export type ChatLineMark = { removed: ChatLineRemoval; timeoutSeconds?: number };

// A redemption shown as a chat line: a custom reward, an automatic reward or a Power-up, with what it cost.
// A live hub event and the stored history give the same line.
export type ChatLineRedemption = {
  redemption: {
    kind: 'reward' | 'automatic_reward' | 'custom_power_up' | 'power_up';
    title: string;
    cost: number;
    costUnit: 'channel_points' | 'bits';
  };
};

// A channel event (a follow, a hype train, a poll) shown as a chat line. A live hub event and the stored
// history give the same line.
export type ChatLineEvent = {
  event: {
    type: string;
    amount: number | null;
    title: string | null;
    tier: string | null;
    months: number | null;
    // A YouTube Super Chat's price, and whether it came with a Super Sticker's picture.
    amountDisplay?: string | null;
    sticker?: boolean;
  };
};

// A review-queue item shown as a chat line for the moderators: held, flagged, and later resolved.
export type ChatLineAttention = { attention: components['schemas']['ModerationQueueItem'] };

// The marker of the start of a stream in the feed: the hard line between the earlier chat and this stream's.
export type ChatLineStreamStart = { streamStart: { startedAt: string } };

// The feed a line was sent from: the operator chat or the viewer chat, each with its own send endpoint.
export type SendFeed = 'operator' | 'viewer';

// A line this browser sent, shown before the server's copy arrives. `messageId` is the platform's id once the
// send call returns it; a refused send keeps the text with the reason, and AutoMod's hold says so.
export type ChatLineSending = {
  sending: {
    state: 'pending' | 'failed' | 'held';
    feed: SendFeed;
    messageId: string | null;
    reason: string | null;
  };
  // The row key that stays the same when the server's copy takes the pending line's place.
  localKey: string;
};

// A sent line the server's copy did not reach in time. It shows as sent and keeps the receipt's id (null when
// the receipt had none), so a copy that arrives later still takes its place.
export type ChatLineUnconfirmed = { unconfirmed: { messageId: string | null } };

// A command message drawn as a command line: its outcome and the bot replies bundled into it. The feed
// builds this; the server never sends it.
export type ChatLineCommand = { command: { outcome: CommandOutcome | null; replies: ChatLine[] } };

export type ChatLine =
  Omit<ChatMessagePayload, 'kind' | 'removed' | 'event' | 'redemption'> &
  Partial<Pick<ChatMessagePayload, 'kind' | 'removed'>> &
  Partial<Pick<ChatLineMark, 'timeoutSeconds'>> &
  Partial<ChatLineRedemption> &
  Partial<ChatLineEvent> &
  Partial<ChatLineAttention> &
  Partial<ChatLineStreamStart> &
  Partial<ChatLineSending> &
  Partial<ChatLineUnconfirmed> &
  Partial<ChatLineCommand>;

export const chatMessageMaxLength = 500;

export type ChatScope = 'this_channel';

export type SendChatInput = {
  message: string;
  senderIdentity?: string;
  replyToMessageId?: string | null;
};

export type TimeoutInput = {
  targetUserId: string;
  durationSeconds: number;
  reason?: string | null;
};

export type BanInput = {
  targetUserId: string;
  scope: ChatScope;
  reason?: string | null;
};

export type UnbanInput = { targetUserId: string; scope: ChatScope };

// eslint-disable-next-line no-restricted-syntax -- every chat endpoint's error body has a different generated type, so the input must accept any of them
function ensureOk(response: Response, what: ApiOperation, error: unknown): void {
  if (!response.ok)
    throw failed(what, response.status, error);
}

// Lines that arrived live while the history call ran stay; the history wins on a shared id. Every line takes
// its place by time: a refetch after a restart keeps older cached lines too, and those belong above, not
// under today's chat (owner 2026-10-14: "where do these come from? they are not from now").
// A live event line goes when the history holds the chat line that tells the same event.
function mergeHistory(history: ChatLine[], live: ChatLine[] | undefined): ChatLine[] {
  const known = new Set<string>(history.map((line) => line.id));
  const fresh: ChatLine[] = (live ?? []).filter((line) =>
    !known.has(line.id) && !hasChatTwin(history, line));
  const joined = merge(history, fresh);
  const confirmed = fresh.some(isAwaitingCopy)
    ? history.reduce<readonly ChatLine[]>((lines, line) =>
        confirmSent(lines, line) ?? lines, joined)
    : joined;

  return [...confirmed]
    .sort((a, b) =>
      Date.parse(a.timestamp) - Date.parse(b.timestamp))
    .slice(-chatLineLimit);
}

async function readChatHistory(queries: QueryClient, id: string): Promise<ChatLine[]> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/chat/messages', {
    params: { path: { version: '1', channelId: id }, query: { limit: chatLineLimit } },
  });

  ensureOk(response, 'chat history', error);

  const live = queries.getQueryData<ChatLine[]>(chatKey(id));

  return mergeHistory(storedLines(data?.data), live);
}

// The realtime layer keeps this entry current, so it never goes stale by age; a prefetch fills it once.
export function chatHistoryOptions(
  queries: QueryClient,
  id: string,
) {
  return {
    queryKey: chatKey(id),
    queryFn: () => readChatHistory(queries, id),
    staleTime: Infinity,
  } as const satisfies {
    queryKey: KeyParts;
    queryFn: () => Promise<ChatLine[]>;
    staleTime: number;
  };
}

export function useChatHistory(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChatLine[], Error> {
  const queries = useQueryClient();

  return useQuery({
    queryKey: computed(() => chatKey(toValue(channelId))),
    queryFn: () => readChatHistory(queries, toValue(channelId) as string),
    enabled: computed(() => toValue(channelId) !== null),
    staleTime: Infinity,
  });
}

async function readChatThread(
  channelId: string,
  messageId: string,
  viewer: boolean,
): Promise<ChatLine[]> {
  const path = {
    version: '1',
    channelId,
    messageId,
  };
  const { data, error, response } = viewer
    ? await client.GET('/api/v{version}/channels/{channelId}/chat/viewer/messages/{messageId}/thread', {
        params: { path },
      })
    : await client.GET('/api/v{version}/channels/{channelId}/chat/messages/{messageId}/thread', {
        params: { path },
      });

  ensureOk(response, 'chat thread', error);

  return storedLines(data?.data);
}

export function useChatThread(
  channelId: MaybeRefOrGetter<string | null>,
  messageId: MaybeRefOrGetter<string | null>,
  viewer: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<ChatLine[], Error> {
  return useQuery({
    queryKey: computed(() => [
      ...chatKey(toValue(channelId)), 'thread', toValue(viewer), toValue(messageId),
    ]),
    queryFn: () => readChatThread(
      toValue(channelId) as string,
      toValue(messageId) as string,
      toValue(viewer),
    ),
    enabled: computed(() => toValue(channelId) !== null && toValue(messageId) !== null),
  });
}

// Read from the endpoint, so the server's British DTO name stays out of our code.
type ChatEmotesGet = paths['/api/v{version}/channels/{channelId}/chat/emotes']['get'];
type ChatEmotesBody = ChatEmotesGet['responses'][200]['content']['application/json'];

export type ChatEmoteEntry = NonNullable<ChatEmotesBody['data']>[number];

// The emotes you can use here, your own cross-channel emotes included. The emotes are always yours; sending as
// the bot is offered only to the broadcaster with their own bot (useCanSendAsBot, Stoney 2026-12-12).
async function readChatEmotes(id: string): Promise<ChatEmoteEntry[]> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/chat/emotes', {
    params: {
      path: { version: '1', channelId: id },
      query: { senderIdentity: 'you' },
    },
  });

  ensureOk(response, 'chat emotes', error);

  return [...(data?.data ?? [])];
}

const chatEmotesKey = (channelId: string | null): KeyParts => [...chatKey(channelId), 'emotes'];

// Stoney 2026-11-10: he subscribed to a channel, Twitch showed the new emotes at once and our chat did not.
// Your emotes change with every subscription. The list is old after half a minute, so a return to the tab or
// an opened picker reads it again, and an open chat reads it every minute.
export const emotesFresh = {
  staleTime: 30_000,
  refetchInterval: 60_000,
} as const;

export function chatEmotesOptions(
  id: string,
) {
  return {
    queryKey: chatEmotesKey(id),
    queryFn: () => readChatEmotes(id),
    ...emotesFresh,
  } as const satisfies {
    queryKey: KeyParts;
    queryFn: () => Promise<ChatEmoteEntry[]>;
    staleTime: number;
    refetchInterval: number;
  };
}

export function useChatEmotes(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChatEmoteEntry[], Error> {
  return useQuery({
    queryKey: computed(() => chatEmotesKey(toValue(channelId))),
    queryFn: () => readChatEmotes(toValue(channelId) as string),
    enabled: computed(() =>
      toValue(channelId) !== null),
    ...emotesFresh,
  });
}

// Whether you may send as the bot here: only the broadcaster, with the channel's own bot account. The server
// decides and refuses a bot send otherwise, so the composer offers the choice only when this says yes.
async function readCanSendAsBot(id: string): Promise<boolean> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/chat/sender-options', {
    params: { path: { version: '1', channelId: id } },
  });

  ensureOk(response, 'chat sender options', error);

  return data?.data?.canSendAsBot ?? false;
}

export function useCanSendAsBot(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<boolean, Error> {
  return useQuery({
    queryKey: computed(() => [...chatKey(toValue(channelId)), 'sender-options']),
    queryFn: () => readCanSendAsBot(toValue(channelId) as string),
    enabled: computed(() =>
      toValue(channelId) !== null),
  });
}

// The viewer chat (spec chat-client.md section 9a): the same feed for a signed-in viewer, read and sent through the
// participant endpoints. Its own cache, so it never mixes with the operator feed; the hub files into both.
export const viewerChatKey = (channelId: string | null): KeyParts => [...chatKey(channelId), 'viewer'];

export const viewerChatLineLimit = 100;

export const viewerChatEmotesKey = (channelId: string | null): KeyParts => [...viewerChatKey(channelId), 'emotes'];

export type ViewerSendInput = Pick<SendChatInput, 'message' | 'replyToMessageId'>;

async function readViewerChat(queries: QueryClient, id: string): Promise<ChatLine[]> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/chat/viewer/messages', {
    params: { path: { version: '1', channelId: id }, query: { limit: viewerChatLineLimit } },
  });

  ensureOk(response, 'viewer chat', error);

  const live = queries.getQueryData<ChatLine[]>(viewerChatKey(id));

  return mergeHistory(storedLines(data?.data), live);
}

export function useViewerChatHistory(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChatLine[], Error> {
  const queries = useQueryClient();

  return useQuery({
    queryKey: computed(() =>
      viewerChatKey(toValue(channelId))),
    queryFn: () =>
      readViewerChat(queries, toValue(channelId) as string),
    enabled: computed(() =>
      toValue(channelId) !== null),
    staleTime: Infinity,
  });
}

async function readViewerChatEmotes(id: string): Promise<ChatEmoteEntry[]> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/chat/viewer/emotes', {
    params: { path: { version: '1', channelId: id } },
  });

  ensureOk(response, 'viewer chat emotes', error);

  return [...(data?.data ?? [])];
}

export function useViewerChatEmotes(
  channelId: MaybeRefOrGetter<string | null>,
): UseQueryReturnType<ChatEmoteEntry[], Error> {
  return useQuery({
    queryKey: computed(() =>
      viewerChatEmotesKey(toValue(channelId))),
    queryFn: () =>
      readViewerChatEmotes(toValue(channelId) as string),
    enabled: computed(() =>
      toValue(channelId) !== null),
    ...emotesFresh,
  });
}

// A viewer only ever speaks as themselves, on their own Twitch account: the body has no sender choice.
// Returns the platform's id of the sent message, so the feed can match the hub's copy to it.
export async function sendViewerChatMessage(
  channelId: string,
  input: ViewerSendInput,
): Promise<string | null> {
  if (input.message.length > chatMessageMaxLength)
    throw failed('chat message too long', 400);

  const { data, error, response } = await client.POST('/api/v{version}/channels/{channelId}/chat/viewer/messages', {
    params: { path: { version: '1', channelId } },
    body: {
      message: input.message,
      replyToMessageId: input.replyToMessageId ?? null,
    },
  });

  ensureOk(response, 'viewer chat send', error);

  return data?.data?.messageId ?? null;
}

// A search page may come back short with a cursor (the server scans a bounded slice per call), so the
// reader keeps going back until the cursor is null: then the first message has been searched.
export type ChatSearchPage = { messages: ChatLine[]; nextCursor: string | null };

export const chatSearchMinLength = 2;

const chatSearchKey = (channelId: string | null, query: string): KeyParts => [
  'channels',
  channelId,
  'chat',
  'search',
  query,
];

async function readSearchPage(
  channelId: string,
  query: string,
  before: string | undefined,
): Promise<ChatSearchPage> {
  const { data, error, response } = await client.GET('/api/v{version}/channels/{channelId}/chat/search', {
    params: { path: { version: '1', channelId }, query: { q: query, before } },
  });

  ensureOk(response, 'chat search', error);

  return {
    messages: storedLines(data?.data?.messages),
    nextCursor: data?.data?.nextCursor ?? null,
  };
}

export function useChatSearch(
  channelId: MaybeRefOrGetter<string | null>,
  query: MaybeRefOrGetter<string>,
): UseInfiniteQueryReturnType<InfiniteData<ChatSearchPage>, Error> {
  return useInfiniteQuery({
    queryKey: computed(() => chatSearchKey(toValue(channelId), toValue(query))),
    queryFn: ({ pageParam }: { pageParam: string | undefined }): Promise<ChatSearchPage> =>
      readSearchPage(toValue(channelId) as string, toValue(query), pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last: ChatSearchPage): string | undefined =>
      last.nextCursor ?? undefined,
    enabled: computed(() =>
      toValue(channelId) !== null && toValue(query).length >= chatSearchMinLength),
  });
}

export const userChatKey = (channelId: string | null, userId: string | null): KeyParts => [
  'channels',
  channelId,
  'chat',
  'users',
  userId,
];

async function readUserChatPage(
  channelId: string,
  userId: string,
  before: string | undefined,
): Promise<ChatSearchPage> {
  const { data, error, response } = await client.GET(
    '/api/v{version}/channels/{channelId}/chat/users/{userId}/messages',
    { params: { path: {
      version: '1',
      channelId,
      userId,
    }, query: { before } } },
  );

  ensureOk(response, 'user chat', error);

  return {
    messages: storedLines(data?.data?.messages),
    nextCursor: data?.data?.nextCursor ?? null,
  };
}

// One person's whole stored chat in this channel, newest first. The id is the internal one
// (CommunityRow.internalUserId); a null id reads nothing.
export function useUserChat(
  channelId: MaybeRefOrGetter<string | null>,
  userId: MaybeRefOrGetter<string | null>,
): UseInfiniteQueryReturnType<InfiniteData<ChatSearchPage>, Error> {
  return useInfiniteQuery({
    queryKey: computed(() => userChatKey(toValue(channelId), toValue(userId))),
    queryFn: ({ pageParam }: { pageParam: string | undefined }): Promise<ChatSearchPage> =>
      readUserChatPage(toValue(channelId) as string, toValue(userId) as string, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: nextUserChatPage,
    enabled: computed(() => toValue(channelId) !== null && toValue(userId) !== null),
  });
}

const nextUserChatPage = (last: ChatSearchPage): string | undefined =>
  last.nextCursor ?? undefined;

// The first page of the profile's Chat tab for one internal user id, as a prefetch warms it.
export function userChatOptions(channelId: string, userId: string) {
  return {
    queryKey: userChatKey(channelId, userId),
    queryFn: ({ pageParam }: { pageParam: string | undefined }): Promise<ChatSearchPage> =>
      readUserChatPage(channelId, userId, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: nextUserChatPage,
    pages: 1,
  };
}

// Returns the platform's id of the sent message, so the feed can match the hub's copy to it.
export async function sendChatMessage(
  channelId: string,
  input: SendChatInput,
): Promise<string | null> {
  if (input.message.length > chatMessageMaxLength)
    throw failed('chat message too long', 400);

  const { data, error, response } = await client.POST('/api/v{version}/channels/{channelId}/chat/messages', {
    params: { path: { version: '1', channelId } },
    body: {
      message: input.message,
      senderIdentity: input.senderIdentity ?? 'you',
      replyToMessageId: input.replyToMessageId ?? null,
    },
  });

  ensureOk(response, 'chat send', error);

  return data?.data?.messageId ?? null;
}

export function useSendChat(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: (input: SendChatInput) =>
      sendChatMessage(toValue(channelId) as string, input),
  });
}

export function useDeleteChatMessage(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (messageId: string): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/channels/{channelId}/chat/messages/{messageId}',
        {
          params: {
            path: {
              version: '1',
              channelId: toValue(channelId) as string,
              messageId,
            },
          },
        },
      );

      ensureOk(response, 'chat delete', error);
    },
  });
}

export function useTimeoutUser(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (input: TimeoutInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/actions',
        {
          params: { path: { version: '1', channelId: toValue(channelId) as string } },
          body: {
            action: 'timeout',
            targetUserId: input.targetUserId,
            durationSeconds: input.durationSeconds,
            reason: input.reason ?? null,
          },
        },
      );

      ensureOk(response, 'chat timeout', error);
    },
  });
}

export function useBanUser(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (input: BanInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/actions/ban',
        {
          params: { path: { version: '1', channelId: toValue(channelId) as string } },
          body: {
            targetTwitchUserId: input.targetUserId,
            scope: input.scope,
            reason: input.reason ?? null,
          },
        },
      );

      ensureOk(response, 'chat ban', error);
    },
  });
}

export function useUnbanUser(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (input: UnbanInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/moderation/actions/unban',
        {
          params: { path: { version: '1', channelId: toValue(channelId) as string } },
          body: { targetTwitchUserId: input.targetUserId, scope: input.scope },
        },
      );

      ensureOk(response, 'chat unban', error);
    },
  });
}

// A Twitch announcement: the highlighted line at the top of the chat, in the channel's own color.
export function useSendAnnouncement(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (message: string): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/chat/announce',
        {
          params: { path: { version: '1', channelId: toValue(channelId) as string } },
          body: { message },
        },
      );

      ensureOk(response, 'chat announce', error);
    },
  });
}

export type WhisperInput = { toTwitchUserId: string; message: string };

// A whisper from the signed-in person's own Twitch account, as /w does in Twitch chat.
export function useSendWhisper(
  channelId: MaybeRefOrGetter<string | null>,
) {
  return useMutation({
    mutationFn: async (input: WhisperInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/chat/whispers',
        {
          params: { path: { version: '1', channelId: toValue(channelId) as string } },
          body: input,
        },
      );

      ensureOk(response, 'chat whisper', error);
    },
  });
}
