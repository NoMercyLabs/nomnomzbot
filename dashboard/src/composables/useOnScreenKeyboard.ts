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

import { createSharedComposable, useEventListener } from '@vueuse/core';
import { computed, ref } from 'vue';

import { useTouchScreen } from '@/composables/useLayout';

// Less than any phone keyboard, more than a browser's address bar coming and going.
const KEYBOARD_HEIGHT = 150;
const TYPED_IN = 'input, textarea, [contenteditable]:not([contenteditable="false"])';

// Android Chrome makes the page shorter for the keyboard; iOS Safari only shrinks the visual viewport.
function seenHeight(): number {
  const viewport = window.visualViewport;

  return viewport
    ? Math.min(window.innerHeight, Math.round(viewport.height * viewport.scale))
    : window.innerHeight;
}

function isTyping(): boolean {
  return document.activeElement?.matches(TYPED_IN) === true;
}

// Whether the on-screen keyboard is up: a field has the focus and the page lost height against the tallest it
// was at this width. Per width, so a rotation is not a keyboard.
export const useOnScreenKeyboard = createSharedComposable(() => {
  const touch = useTouchScreen();
  const tallest = new Map<number, number>();
  const missing = ref(0);
  const typing = ref(false);

  function measure(): void {
    const width = window.innerWidth;
    const largest = Math.max(tallest.get(width) ?? 0, window.innerHeight);

    tallest.set(width, largest);
    missing.value = largest - seenHeight();
    typing.value = isTyping();
  }

  useEventListener(window, ['resize', 'focusin', 'focusout'], measure, { passive: true });

  if (window.visualViewport) {
    useEventListener(window.visualViewport, 'resize', measure, { passive: true });
  }

  measure();

  const open = computed(() =>
    touch.value && typing.value && missing.value >= KEYBOARD_HEIGHT);

  return { open };
});
