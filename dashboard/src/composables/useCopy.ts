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

import { useTimeoutFn } from '@vueuse/core';
import { computed, ref } from 'vue';

import { i18n } from '@/i18n';

const COPIED_MS = 2000;
const FAILED_MS = 8000;

type CopyState = 'idle' | 'copied' | 'failed';

// A page on plain http has no navigator.clipboard: the call throws a TypeError, and a refused write rejects.
async function writeToClipboard(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);

    return true;
  } catch {
    return false;
  }
}

interface CopyOptions {
  // The page prints the text that is copied, so a person can select it by hand.
  shown?: boolean;
}

// The one copy path: it tries, says Copied only after a real copy, and otherwise says how to get the text.
// The message never holds the text, so a one-time key stays out of the page and the logs.
export function useCopy({ shown = false }: CopyOptions = {}) {
  const blockedKey = shown
    ? 'common.copyBlocked'
    : 'common.copyBlockedHidden';
  const state = ref<CopyState>('idle');
  const resetAfter = computed<number>(() =>
    state.value === 'failed'
      ? FAILED_MS
      : COPIED_MS);
  const reset = useTimeoutFn(
    () => {
      state.value = 'idle';
    },
    resetAfter,
    { immediate: false },
  );
  const copied = computed<boolean>(() => state.value === 'copied');
  const failed = computed<boolean>(() => state.value === 'failed');
  const message = computed<string>(() => {
    switch (state.value) {
      case 'copied':
        return i18n.global.t('common.copied');
      case 'failed':
        return i18n.global.t(blockedKey);
      default:
        return '';
    }
  });

  async function copy(text: string): Promise<boolean> {
    const done = await writeToClipboard(text);

    state.value = done
      ? 'copied'
      : 'failed';

    reset.start();

    return done;
  }

  return {
    copy,
    copied,
    failed,
    message,
  } as const;
}
