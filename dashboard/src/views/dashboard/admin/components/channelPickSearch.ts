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

// Finds a streamer's channel by name on the server, for a picker. No list page holds every channel.
import { computed, toValue, type ComputedRef, type MaybeRefOrGetter } from 'vue';

import { useAdminTenants } from '@/api/admin';

import type { AuditPickerOption } from './AuditFilterPicker.vue';

const PICK_SIZE: number = 8;

export function useChannelPickSearch(search: MaybeRefOrGetter<string>) {
  const found = useAdminTenants(() => ({
    search: toValue(search).trim(),
    kind: 'streamer',
    page: 1,
    take: PICK_SIZE,
  }));

  const options = computed<AuditPickerOption[]>(() =>
    (found.data.value?.data ?? []).flatMap(({ channel }) =>
      channel === null
        ? []
        : [{
          id: channel.broadcasterId,
          name: channel.name,
          hint: channel.status,
        } as const satisfies AuditPickerOption]),
  );

  return { options, settled: computed<boolean>(() => found.isSuccess.value) } as const satisfies {
    options: ComputedRef<AuditPickerOption[]>;
    settled: ComputedRef<boolean>;
  };
}
