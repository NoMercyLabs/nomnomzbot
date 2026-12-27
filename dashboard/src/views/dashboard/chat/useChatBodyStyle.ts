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

import { useElementSize } from '@vueuse/core';
import { computed, onMounted, ref, watch, type ShallowRef } from 'vue';

import { useDocumentTop } from '@/composables/useDocumentTop';
import { useNarrowScreen } from '@/composables/useLayout';

type ChatFrame = {
  // The viewer frame grows with its page at every width.
  viewer: boolean;
  poppedOut: () => boolean;
};

// Below md the frame lets the page grow, so the chat body takes the screen height left under whatever stands above
// it and above the bottom bar. The feed scrolls inside that, so it opens at its newest line and the bar covers nothing.
export function useChatBodyStyle(
  body: Readonly<ShallowRef<HTMLElement | null>>,
  frame: ChatFrame,
) {
  const narrow = useNarrowScreen();
  const bottomBar = ref<HTMLElement | null>(null);

  // The bottom of the frame holds the bar on a phone and the safe area on every screen, so both leave the chat room.
  function findBottomBar(): void {
    bottomBar.value = document.querySelector<HTMLElement>('[data-slot=frame-bottom],[data-slot=viewer-nav]');
  }

  onMounted(findBottomBar);
  watch(narrow, findBottomBar, { flush: 'post' });

  const { height: bottomBarHeight } = useElementSize(bottomBar, { width: 0, height: 0 }, { box: 'border-box' });
  const above = useDocumentTop(body);

  // The viewer frame keeps 6rem of bottom padding for its fixed nav (pb-24), so the body claims what the nav covers.
  return computed(() => {
    if (frame.poppedOut() || (!narrow.value && !frame.viewer))
      return undefined;

    // The wide viewer frame grows with its page too. Its nav stands above the chat, and 1rem of padding is under it.
    if (!narrow.value) {
      return {
        height: `calc(100svh - ${above.value}px - 1rem)`,
        flex: 'none',
      };
    }

    const height = `calc(100svh - ${above.value}px - ${bottomBarHeight.value}px)`;
    const marginBottom = frame.viewer
      ? `calc(${bottomBarHeight.value}px - 6rem)`
      : '0px';

    return {
      height,
      flex: 'none',
      marginBottom,
    };
  });
}
