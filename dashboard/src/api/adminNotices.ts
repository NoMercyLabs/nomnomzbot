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
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { adminAuditPrefix } from './adminAudit';
import { client } from './client';
import { problemError } from './errors';
import type { components } from './schema';
import type { KeyParts } from '@/lib/array';

export type OperatorNotice = components['schemas']['OperatorNotice'];
export type OperatorNoticesPage = components['schemas']['PaginatedResponseOfOperatorNotice'];

const version = '1';

export const operatorNoticesPrefix = (broadcasterId: string): KeyParts => [
  'admin',
  'tenant',
  broadcasterId,
  'notices',
];

export type OperatorNoticesParams = {
  broadcasterId: string;
  page: number;
  take: number;
};

function noticesKey({ broadcasterId, page, take }: OperatorNoticesParams): KeyParts {
  return [...operatorNoticesPrefix(broadcasterId), { page, take }];
}

// The notices sent to one channel, newest first. A notice that was taken back is not in the list.
export function useOperatorNotices(
  params: MaybeRefOrGetter<OperatorNoticesParams>,
): UseQueryReturnType<OperatorNoticesPage, Error> {
  return useQuery({
    queryKey: computed(() => noticesKey(toValue(params))),
    queryFn: async (): Promise<OperatorNoticesPage> => {
      const { broadcasterId, page, take } = toValue(params);
      const { data, error, response } = await client.GET(
        '/api/v{version}/admin/channels/{broadcasterId}/notices',
        {
          params: {
            path: { version, broadcasterId },
            query: { Page: page, Take: take },
          },
        },
      );

      if (error !== undefined)
        throw problemError('operator notices', response.status, error);

      return data ?? {};
    },
    placeholderData: keepPreviousData,
  });
}

// Both changes write an audit row, and the audit push can arrive before that row is saved.
async function reloadNotices(queries: QueryClient, broadcasterId: string): Promise<void> {
  await Promise.all([
    queries.invalidateQueries({ queryKey: operatorNoticesPrefix(broadcasterId) }),
    queries.invalidateQueries({ queryKey: adminAuditPrefix }),
  ]);
}

export type SendNoticeInput = { broadcasterId: string; text: string };

export function useSendOperatorNotice() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ broadcasterId, text }: SendNoticeInput): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/admin/channels/{broadcasterId}/notices',
        { params: { path: { version, broadcasterId } }, body: { text } },
      );

      if (error !== undefined)
        throw problemError('operator notice send', response.status, error);
    },
    onSuccess: (_data: void, { broadcasterId }: SendNoticeInput) =>
      reloadNotices(queries, broadcasterId),
  });
}

export type TakeBackNoticeInput = { broadcasterId: string; noticeId: string };

// A refusal means the list is out of date (somebody just closed the notice), so it reloads then too.
export function useTakeBackOperatorNotice() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ broadcasterId, noticeId }: TakeBackNoticeInput): Promise<void> => {
      const { error, response } = await client.DELETE(
        '/api/v{version}/admin/channels/{broadcasterId}/notices/{noticeId}',
        { params: { path: {
          version,
          broadcasterId,
          noticeId,
        } } },
      );

      if (error !== undefined)
        throw problemError('operator notice take back', response.status, error);
    },
    onSettled: (_data, _error, { broadcasterId }: TakeBackNoticeInput) =>
      reloadNotices(queries, broadcasterId),
  });
}
