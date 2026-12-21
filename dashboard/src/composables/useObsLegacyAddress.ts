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

import { computed, type ComputedRef } from 'vue';

import { useObsConnection } from '@/api/obs';

import { useChannelIdWhen } from './useCan';

// The day the old OBS bridge address stops working, while a browser source still uses it; null when none
// does. The OBS page and the VTS page both show the notice, so the rule lives here once.
export function useObsLegacyAddressDeadline(): ComputedRef<string | null> {
  const channelId = useChannelIdWhen('obs:config:read');
  const connection = useObsConnection(channelId);

  return computed(() =>
    connection.data.value?.legacyBridgeAddressInUse
      ? (connection.data.value.legacyBridgeAddressAllowedUntil ?? null)
      : null);
}
