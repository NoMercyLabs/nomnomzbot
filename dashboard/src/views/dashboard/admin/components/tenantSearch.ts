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

import type { QueryObserverResult } from '@tanstack/vue-query';
import { computed, type Ref } from 'vue';

import {
  useAdminChannelChoices,
  useAdminTenants,
  type AdminChannelPage,
  type AdminTenant,
  type AdminTenantsPage,
  type ChannelChoice,
} from '@/api/admin';
import { usePanelState } from '@/composables/usePanelState';
import { usePickerSearch } from '@/composables/usePickerSearch';
import type { PersonChoice } from '@/lib/person';

const PICK_SIZE = 20;

type PickQuery<Answer> = {
  data: Ref<Answer | undefined>;
  isPending: Ref<boolean>;
  isError: Ref<boolean>;
  isPlaceholderData: Ref<boolean>;
  error: Ref<Error | null>;
  refetch: () => Promise<QueryObserverResult<Answer, Error>>;
};

function usePickAnswer<Answer>(
  waiting: Ref<boolean>,
  found: PickQuery<Answer>,
  choicesOf: (answer: Answer) => PersonChoice[],
) {
  const answer = usePanelState(found, (data: Answer) =>
    choicesOf(data).length === 0);
  // The query keeps the rows of the last name until the next answer is in.
  const state = computed(() =>
    waiting.value || found.isPlaceholderData.value
      ? 'loading'
      : answer.value);
  const people = computed<PersonChoice[]>(() =>
    state.value === 'ready' && found.data.value !== undefined
      ? choicesOf(found.data.value)
      : []);

  return {
    state,
    people,
    error: found.error,
    retry: () => void found.refetch(),
  } as const;
}

// Finds rows of the tenants list by name on the server, for a picker: no list page holds everybody. The owner says
// which choices one row gives, the person or their channels. Nothing is asked before a name is typed.
export function useTenantSearch(
  scope: { kind?: 'streamer' },
  choicesOf: (tenant: AdminTenant) => PersonChoice[],
) {
  const { search, asked, waiting } = usePickerSearch();
  const name = computed(() => asked.value.trim());
  const found = useAdminTenants(
    () => ({
      ...scope,
      search: name.value,
      page: 1,
      take: PICK_SIZE,
    }),
    () => name.value !== '',
  );

  const choices = (page: AdminTenantsPage): PersonChoice[] => (page.data ?? []).flatMap(choicesOf);
  const answer = usePickAnswer(waiting, found, choices);

  return { search, ...answer } as const;
}

const toChoice = (channel: ChannelChoice) => ({
  platform: channel.provider,
  id: channel.id,
  label: channel.displayName,
  subLabel: channel.login,
  imageUrl: channel.profileImageUrl ?? null,
}) as const satisfies PersonChoice;

const toChoices = (channels: ChannelChoice[]): PersonChoice[] => channels.map(toChoice);

// Finds channels by name, suspended ones too, behind the key of the page that asks.
export function useChannelChoiceSearch(page: () => AdminChannelPage) {
  const { search, asked, waiting } = usePickerSearch();
  const found = useAdminChannelChoices(page, () =>
    asked.value.trim());
  const answer = usePickAnswer(waiting, found, toChoices);

  return { search, ...answer } as const;
}
