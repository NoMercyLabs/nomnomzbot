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
import type { KeyParts } from '@/lib/array';

export type TrustSafetyReviewItem = components['schemas']['TrustSafetyReviewItem'];
export type CrossTenantAbuseSignal = components['schemas']['CrossTenantAbuseSignal'];
export type NetworkBlock = components['schemas']['NetworkBlock'];
export type NetworkBlockPreview = components['schemas']['NetworkBlockPreview'];

// Every read and action of the desk is audited with the operator's reason, so each call carries it.
export type ReviewTarget = {
  detectionId: string;
  justification: string;
};

export type LiftTarget = {
  blockId: string;
  justification: string;
};

// No `reason` is sent: the bot puts that one in the ban on Twitch, where the moderators of each channel read it.
// The justification stays in the audit log.
export type ApplyBlockTarget = {
  targetTwitchUserId: string;
  justification: string;
  confirmedTenantCount: number;
};

export type PreviewParams = {
  targetTwitchUserId: string;
  justification: string;
};

export type TrustSafetyReviewPage =
  components['schemas']['PaginatedResponseOfTrustSafetyReviewItem'];

const version = '1';

export const REVIEW_TAKE: number = 50;

export const trustSafetyPrefix: KeyParts = ['admin', 'trust-safety'];

export function useReviewQueue(
  justification: MaybeRefOrGetter<string>,
  allowed: MaybeRefOrGetter<boolean>,
  page: MaybeRefOrGetter<number>,
): UseQueryReturnType<TrustSafetyReviewPage, Error> {
  return useQuery({
    queryKey: computed((): KeyParts => [
      'admin',
      'trust-safety',
      'review-queue',
      toValue(justification),
      toValue(page),
    ]),
    enabled: computed(() => toValue(allowed) && toValue(justification).trim() !== ''),
    queryFn: async (): Promise<TrustSafetyReviewPage> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/admin/trust-safety/review-queue',
        {
          params: {
            path: { version },
            query: {
              justification: toValue(justification),
              Page: toValue(page),
              Take: REVIEW_TAKE,
            },
          },
        },
      );

      if (error !== undefined)
        throw problemError('trust safety review queue', response.status, error);

      return data ?? {};
    },
    placeholderData: keepPreviousData,
  });
}

export function useCrossTenantSignals(
  justification: MaybeRefOrGetter<string>,
  allowed: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<CrossTenantAbuseSignal[], Error> {
  return useQuery({
    queryKey: computed((): KeyParts => [
      'admin',
      'trust-safety',
      'signals',
      toValue(justification),
    ]),
    enabled: computed(() => toValue(allowed) && toValue(justification).trim() !== ''),
    queryFn: async (): Promise<CrossTenantAbuseSignal[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/admin/trust-safety/cross-tenant-signals',
        { params: { path: { version }, query: { justification: toValue(justification) } } },
      );

      if (error !== undefined)
        throw problemError('trust safety signals', response.status, error);

      return data?.data ?? [];
    },
  });
}

export function useNetworkBlocks(
  justification: MaybeRefOrGetter<string>,
  allowed: MaybeRefOrGetter<boolean>,
): UseQueryReturnType<NetworkBlock[], Error> {
  return useQuery({
    queryKey: computed((): KeyParts => ['admin', 'trust-safety', 'blocks', toValue(justification)]),
    enabled: computed(() => toValue(allowed) && toValue(justification).trim() !== ''),
    queryFn: async (): Promise<NetworkBlock[]> => {
      const { data, error, response } = await client.GET(
        '/api/v{version}/admin/trust-safety/network-blocks',
        { params: { path: { version }, query: { justification: toValue(justification) } } },
      );

      if (error !== undefined)
        throw problemError('trust safety network blocks', response.status, error);

      return data?.data ?? [];
    },
  });
}

// The blast radius a block would touch. The bot recomputes it on apply, so the page confirms this exact count.
export function useBlockPreview(
  params: MaybeRefOrGetter<PreviewParams | null>,
): UseQueryReturnType<NetworkBlockPreview | null, Error> {
  return useQuery({
    queryKey: computed((): KeyParts => ['admin', 'trust-safety', 'preview', toValue(params)]),
    enabled: computed(() => toValue(params) !== null),
    staleTime: 0,
    // An unknown account answers 404 every time, so the operator sees the failure at once instead of after the retries.
    retry: false,
    queryFn: async (): Promise<NetworkBlockPreview | null> => {
      const target = toValue(params);

      if (target === null)
        return null;

      const { data, error, response } = await client.GET(
        '/api/v{version}/admin/trust-safety/network-blocks/preview',
        { params: { path: { version }, query: target } },
      );

      if (error !== undefined)
        throw problemError('trust safety block preview', response.status, error);

      return data?.data ?? null;
    },
  });
}

export function useConfirmReview() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ detectionId, justification }: ReviewTarget): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/admin/trust-safety/review-queue/{detectionId}/confirm',
        { params: { path: { version, detectionId }, query: { justification } } },
      );

      if (error !== undefined)
        throw problemError('trust safety confirm', response.status, error);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: trustSafetyPrefix }),
  });
}

// An overturn answers with what still bans the account, if anything.
export function useOverturnReview() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ detectionId, justification }: ReviewTarget) => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/admin/trust-safety/review-queue/{detectionId}/overturn',
        { params: { path: { version, detectionId }, query: { justification } } },
      );

      if (error !== undefined)
        throw problemError('trust safety overturn', response.status, error);

      return data?.data?.heldBy;
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: trustSafetyPrefix }),
  });
}

export function useApplyNetworkBlock() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (body: ApplyBlockTarget): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/admin/trust-safety/network-blocks',
        { params: { path: { version } }, body },
      );

      if (error !== undefined)
        throw problemError('trust safety block apply', response.status, error);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: trustSafetyPrefix }),
  });
}

export function useLiftNetworkBlock() {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async ({ blockId, justification }: LiftTarget): Promise<void> => {
      const { error, response } = await client.POST(
        '/api/v{version}/admin/trust-safety/network-blocks/{blockId}/lift',
        { params: { path: { version, blockId }, query: { justification } } },
      );

      if (error !== undefined)
        throw problemError('trust safety block lift', response.status, error);
    },
    onSuccess: () => queries.invalidateQueries({ queryKey: trustSafetyPrefix }),
  });
}
