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
import { useI18n } from 'vue-i18n';

import { useDeletedChannels, useRestoreChannel } from '@/api/channelManagement';
import { errorText } from '@/lib/errors';

import { useCurrentChannel } from './useCurrentChannel';

// The way back for a person whose own channel is deleted and who has no other: without it a sign-in ends at an
// empty dashboard. Only the button restores; the sign-in itself never does.
export function useRestoreOffer() {
  const { t } = useI18n();
  const { channels, isLoaded } = useCurrentChannel();
  const isWanted = computed(() =>
    isLoaded.value && !channels.value.some((channel) => channel.kind === 'own'));
  const deleted = useDeletedChannels(isWanted);
  const restoring = useRestoreChannel();

  const rows = computed(() =>
    isWanted.value
      ? deleted.data.value ?? []
      : []);
  const isFailed = computed(() =>
    isWanted.value && deleted.isError.value && rows.value.length === 0);

  return {
    rows,
    isFailed,
    isOpen: computed(() => rows.value.length > 0 || isFailed.value),
    // The bot answered, and there is no channel of this person: none in use and none to bring back.
    isNothingLeft: computed(() =>
      isWanted.value && deleted.isSuccess.value && rows.value.length === 0),
    isBusy: computed(() => restoring.isPending.value),
    error: computed(() =>
      restoring.error.value === null
        ? undefined
        : errorText(restoring.error.value, t)),
    retry: () => void deleted.refetch(),
    restore: (id: string) => {
      restoring.mutate(id);
    },
  };
}

export type RestoreOffer = ReturnType<typeof useRestoreOffer>;
