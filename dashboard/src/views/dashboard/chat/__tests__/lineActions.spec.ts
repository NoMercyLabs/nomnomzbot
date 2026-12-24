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

import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { useLineActions } from '../lineActions';

const touch = ref(false);
const roomy = ref(true);

vi.mock('@/composables/useLayout', () => ({
  useTouchScreen: () => touch,
  useFits: () => ({ fits: roomy }),
}));

describe('how a chat line offers its actions', () => {
  beforeEach(() => {
    touch.value = false;
    roomy.value = true;
  });

  it('gives a mouse all buttons in a wide feed', () => {
    expect(useLineActions(ref(null)).value).toBe('full');
  });

  // Stoney 2026-12-24: "why did you change desktop? it has room and hover abilities?"
  it('keeps buttons for a mouse when the feed gets narrow, only fewer', () => {
    const actions = useLineActions(ref(null));

    roomy.value = false;

    expect(actions.value).toBe('short');
  });

  it.each([true, false])('gives a finger the menu, room for the buttons: %s', (room) => {
    touch.value = true;
    roomy.value = room;

    expect(useLineActions(ref(null)).value).toBe('menu');
  });
});
