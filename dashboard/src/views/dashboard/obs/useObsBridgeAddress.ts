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

import { useQueryClient } from '@tanstack/vue-query';
import { ref, type Ref } from 'vue';

import { obsConnectionKey, readObsBridgeSetup, useObsRotateBridgeAddress } from '@/api/obs';

import { toastObsError } from './obsToast';

// The bridge address has a secret token. The bot shows the full address once: when the token is made or
// rotated. Every later read is masked, so it is never copied; the person makes a new address instead.
export function useObsBridgeAddress(channelId: Ref<string | null>) {
  const revealed = ref<string | null>(null);
  const hidden = ref<boolean>(false);
  const confirming = ref<boolean>(false);
  const rotation = useObsRotateBridgeAddress(channelId);
  const queries = useQueryClient();

  // The address to copy, or null when the bot only has the masked one.
  async function resolve(): Promise<string | null> {
    if (!channelId.value)
      return null;

    const setup = await readObsBridgeSetup(channelId.value);

    // The first read makes the bridge link, so the saved connection may have changed its route. Not
    // awaited: the copy must stay inside the person's click.
    void queries.invalidateQueries({ queryKey: obsConnectionKey(channelId.value) });

    hidden.value = !setup.isRevealed;

    if (!setup.isRevealed)
      return null;

    revealed.value = setup.bridgeUrl;

    return setup.bridgeUrl;
  }

  function rotate(): void {
    rotation.mutate(undefined, {
      onSuccess: (setup) => {
        hidden.value = false;
        confirming.value = false;
        revealed.value = setup.bridgeUrl;
      },
      onError: toastObsError,
    });
  }

  function done(): void {
    revealed.value = null;
  }

  return {
    revealed,
    hidden,
    confirming,
    rotating: rotation.isPending,
    resolve,
    rotate,
    done,
  };
}
