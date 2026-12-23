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

import { useLocalStorage } from '@vueuse/core';
import { computed } from 'vue';

import { useOnScreenKeyboard } from '@/composables/useOnScreenKeyboard';

// A page cannot read which key the keyboard shows. It can ask for a Send key and see that Enter has sent.
export function useKeyboardSend(send: () => Promise<boolean>) {
  const keyboard = useOnScreenKeyboard();
  const learned = useLocalStorage('nnz.chat.keyboard-send', false);
  const keyHasSend = computed(() =>
    learned.value && keyboard.open.value);

  async function sendByKey(): Promise<void> {
    const onScreen = keyboard.open.value;
    const sent = await send();

    if (sent && onScreen) {
      learned.value = true;
    }
  }

  return {
    keyHasSend,
    sendByKey,
  };
}
