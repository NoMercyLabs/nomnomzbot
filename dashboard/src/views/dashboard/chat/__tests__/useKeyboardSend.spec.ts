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

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, nextTick, ref } from 'vue';

import { useKeyboardSend } from '@/views/dashboard/chat/useKeyboardSend';

const keyboardOpen = ref(false);

vi.mock('@/composables/useOnScreenKeyboard', () => ({
  useOnScreenKeyboard: () => ({ open: keyboardOpen }),
}));

const stored = 'nnz.chat.keyboard-send';
let scope = effectScope();

function composerThatSends(sent: boolean) {
  return scope.run(() =>
    useKeyboardSend(() =>
      Promise.resolve(sent)))!;
}

beforeEach(() => {
  localStorage.clear();
  keyboardOpen.value = false;
  scope = effectScope();
});

afterEach(() => {
  scope.stop();
});

// Stoney 2026-12-23: a send button in the keyboard, "so we can hide it if available".
describe('the learned Send key', () => {
  it('is learned from an Enter that sent with the on-screen keyboard open', async () => {
    keyboardOpen.value = true;
    const composer = composerThatSends(true);

    await composer.sendByKey();
    await nextTick();

    expect(composer.keyHasSend.value).toBe(true);
    expect(localStorage.getItem(stored)).toBe('true');
  });

  it('is remembered by the next message box on this device', () => {
    localStorage.setItem(stored, 'true');
    keyboardOpen.value = true;

    expect(composerThatSends(true).keyHasSend.value).toBe(true);
  });

  it('gives Send back while the keyboard is closed', () => {
    localStorage.setItem(stored, 'true');

    expect(composerThatSends(true).keyHasSend.value).toBe(false);
  });

  it('is not learned from a physical keyboard', async () => {
    const composer = composerThatSends(true);

    await composer.sendByKey();
    keyboardOpen.value = true;

    expect(composer.keyHasSend.value).toBe(false);
  });

  it('is not learned from an Enter that sent nothing', async () => {
    keyboardOpen.value = true;
    const composer = composerThatSends(false);

    await composer.sendByKey();

    expect(composer.keyHasSend.value).toBe(false);
  });
});
