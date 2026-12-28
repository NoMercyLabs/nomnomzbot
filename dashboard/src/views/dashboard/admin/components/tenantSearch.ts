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

import { computed } from 'vue';

import { useAdminTenants, type AdminTenant, type AdminTenantsPage } from '@/api/admin';
import { usePanelState } from '@/composables/usePanelState';
import { usePickerSearch } from '@/composables/usePickerSearch';
import type { PersonChoice } from '@/lib/person';

const PICK_SIZE = 20;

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
  const answer = usePanelState(found, (page: AdminTenantsPage) =>
    choices(page).length === 0);
  // The query keeps the rows of the last name until the next answer is in.
  const state = computed(() =>
    waiting.value || found.isPlaceholderData.value
      ? 'loading'
      : answer.value);
  const people = computed<PersonChoice[]>(() =>
    state.value === 'ready'
      ? choices(found.data.value ?? {})
      : []);

  return {
    search,
    state,
    people,
    error: found.error,
    retry: () => void found.refetch(),
  } as const;
}
