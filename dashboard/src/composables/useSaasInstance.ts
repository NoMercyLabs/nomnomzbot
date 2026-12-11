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

import { ref, type Ref } from 'vue';

import { ensureQuery } from '@/api/queryClient';
import { systemStatusQuery } from '@/api/system';

// The pages that exist only for hosted billing. A self-hosted instance has no entry and no route for them.
const saasOnlyPages: ReadonlySet<string> = new Set(['dashboard-admin-billing', 'dashboard-settings-billing']);

export type SaasInstance = {
  // False only once the bot has said this is not the hosted deployment; until it answers nothing is hidden.
  holds: (route: string) => boolean;
  isSaas: Ref<boolean | undefined>;
};

export function useSaasInstance() {
  const isSaas = ref<boolean | undefined>();

  ensureQuery(systemStatusQuery).then((instance) => {
    isSaas.value = instance.isSaas;
  });

  return {
    isSaas,
    holds: (route) => !saasOnlyPages.has(route) || isSaas.value !== false,
  } as const satisfies SaasInstance;
}
