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
  type UseQueryReturnType,
} from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import { client } from './client';
import { problemError } from './errors';
import type { components } from './schema';
import { merge, type KeyParts } from '@/lib/array';

export type AdminEventSubTenantHealth = components['schemas']['AdminEventSubTenantHealth'];
export type AdminEventSubTopicHealth = components['schemas']['AdminEventSubTopicHealth'];

export type AdminEventSubHealthPage =
  components['schemas']['PaginatedResponseOfAdminEventSubTenantHealth'];

export type AdminPageParams = {
  page: number;
  take: number;
};

const version = '1';

// The count of broken channels beside this list moves by itself, so the list follows it.
const EVENTSUB_REFRESH_MS: number = 30_000;

export const adminEventSubHealthPrefix: KeyParts = ['admin', 'eventsub-health'];

function eventSubHealthKey(params: AdminPageParams): KeyParts {
  const joined = merge(adminEventSubHealthPrefix, [{ ...params }]);

  return Array.from(joined);
}

export function useAdminEventSubHealth(
  params: MaybeRefOrGetter<AdminPageParams>,
): UseQueryReturnType<AdminEventSubHealthPage, Error> {
  return useQuery({
    queryKey: computed((): KeyParts => eventSubHealthKey(toValue(params))),
    queryFn: async (): Promise<AdminEventSubHealthPage> => {
      const { page, take } = toValue(params);
      const { data, error, response } = await client.GET('/api/v{version}/admin/eventsub/health', {
        params: { path: { version }, query: { Page: page, Take: take } },
      });

      // A refusal is an error state, not an empty registry.
      if (error !== undefined)
        throw problemError('admin eventsub health', response.status, error);

      return data ?? {};
    },
    placeholderData: keepPreviousData,
    refetchInterval: EVENTSUB_REFRESH_MS,
  });
}

export type AdminWebhookDelivery = components['schemas']['AdminWebhookDelivery'];

export type AdminWebhookDeliveriesPage =
  components['schemas']['PaginatedResponseOfAdminWebhookDelivery'];

export type AdminWebhookReplayResult = components['schemas']['AdminWebhookReplayResult'];

export const adminWebhookDeliveriesPrefix: KeyParts = ['admin', 'webhook-deliveries'];

function webhookDeliveriesKey(params: AdminPageParams): KeyParts {
  const joined = merge(adminWebhookDeliveriesPrefix, [{ ...params }]);

  return Array.from(joined);
}

export function useAdminWebhookDeliveries(
  params: MaybeRefOrGetter<AdminPageParams>,
): UseQueryReturnType<AdminWebhookDeliveriesPage, Error> {
  return useQuery({
    queryKey: computed((): KeyParts => webhookDeliveriesKey(toValue(params))),
    queryFn: async (): Promise<AdminWebhookDeliveriesPage> => {
      const { page, take } = toValue(params);
      const { data, error, response } = await client.GET(
        '/api/v{version}/admin/webhooks/deliveries',
        { params: { path: { version }, query: { Page: page, Take: take } } },
      );

      if (error !== undefined)
        throw problemError('admin webhook deliveries', response.status, error);

      return data ?? {};
    },
    placeholderData: keepPreviousData,
  });
}

// A replay appends a new attempt row, so the log is read again afterwards.
export function useAdminWebhookReplay() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (deliveryId: number): Promise<AdminWebhookReplayResult | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/admin/webhooks/deliveries/{deliveryId}/replay',
        { params: { path: { version, deliveryId } } },
      );

      if (error !== undefined)
        throw problemError('admin webhook replay', response.status, error);

      return data?.data ?? null;
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: adminWebhookDeliveriesPrefix }),
  });
}

export type AdminScheduledJob = components['schemas']['AdminScheduledJob'];
export type AdminScheduledJobsPage = components['schemas']['PaginatedResponseOfAdminScheduledJob'];
export type AdminScheduledJobRetryResult = components['schemas']['AdminScheduledJobRetryResult'];

export const adminScheduledJobsPrefix: KeyParts = ['admin', 'scheduled-jobs'];

function scheduledJobsKey(params: AdminPageParams): KeyParts {
  const joined = merge(adminScheduledJobsPrefix, [{ ...params }]);

  return Array.from(joined);
}

export function useAdminScheduledJobs(
  params: MaybeRefOrGetter<AdminPageParams>,
): UseQueryReturnType<AdminScheduledJobsPage, Error> {
  return useQuery({
    queryKey: computed((): KeyParts => scheduledJobsKey(toValue(params))),
    queryFn: async (): Promise<AdminScheduledJobsPage> => {
      const { page, take } = toValue(params);
      const { data, error, response } = await client.GET('/api/v{version}/admin/jobs', {
        params: { path: { version }, query: { Page: page, Take: take } },
      });

      if (error !== undefined)
        throw problemError('admin jobs', response.status, error);

      return data ?? {};
    },
    placeholderData: keepPreviousData,
  });
}

// A retry appends a new queued job and leaves the failed one as it was, so the queue is read again.
export function useAdminScheduledJobRetry() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (taskId: string): Promise<AdminScheduledJobRetryResult | null> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/admin/jobs/{taskId}/retry',
        { params: { path: { version, taskId } } },
      );

      if (error !== undefined)
        throw problemError('admin job retry', response.status, error);

      return data?.data ?? null;
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: adminScheduledJobsPrefix }),
  });
}
