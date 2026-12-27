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

import { useChannelAccess } from '@/api/access';
import { useRequiredOverlays, type RequiredOverlay } from '@/api/widgets';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

export const MUSIC_PLAYER_KEY = 'music_player';

export interface MusicPlayerOverlay {
  player: ComputedRef<RequiredOverlay | undefined>;
  reread: () => void;
}

/** The channel's Music Player overlay; nothing for someone who may not read the overlays. */
export function useMusicPlayerOverlay() {
  const { channelId } = useCurrentChannel();
  const access = useChannelAccess(channelId);
  const canReadOverlays = computed<boolean>(() => access.can('widget:read'));
  const required = useRequiredOverlays(channelId, canReadOverlays);
  const player = computed<RequiredOverlay | undefined>(() =>
    required.data.value?.find((overlay: RequiredOverlay) => overlay.key === MUSIC_PLAYER_KEY));

  function reread(): void {
    if (canReadOverlays.value) {
      void required.refetch();
    }
  }

  return {
    player,
    reread,
  } as const satisfies MusicPlayerOverlay;
}
