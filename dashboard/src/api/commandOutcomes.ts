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

import { useQuery, type QueryClient } from '@tanstack/vue-query';
import { computed, toValue, type MaybeRefOrGetter } from 'vue';

import type { KeyParts } from '@/lib/array';
import type { CommandOutcome, CommandExecutedPayload } from '@/realtime/payloads';

// What the commands of one channel did, by the id of the chat message that asked for each. The hub fills it;
// it sits beside the chat feed, never inside it, so a feed refetch cannot drop an outcome.
export type CommandOutcomes = Readonly<Record<string, CommandOutcome>>;

export const commandOutcomesKey = (channelId: string | null): KeyParts =>
  ['channels', channelId, 'command-outcomes'];

// A run with no asking message (a test fire from the dashboard) has no line to show it on.
export function rememberCommandOutcome(
  queries: QueryClient,
  channelId: string | null,
  run: CommandExecutedPayload,
): void {
  if (!run.messageId || channelId === null) return;

  queries.setQueryData<CommandOutcomes>(commandOutcomesKey(channelId), (known) => ({
    ...known,
    [run.messageId]: run.outcome,
  }));
}

export function useCommandOutcomes(channelId: MaybeRefOrGetter<string | null>) {
  return useQuery<CommandOutcomes>({
    queryKey: computed(() => commandOutcomesKey(toValue(channelId))),
    queryFn: () => ({}),
    initialData: {},
    staleTime: Infinity,
    gcTime: Infinity,
  });
}
