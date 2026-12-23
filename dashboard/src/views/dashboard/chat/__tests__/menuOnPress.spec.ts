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
import { computed, ref } from 'vue';

import { type ChatDisplay, chatDisplayDefaults } from '../chatDisplay';
import { useMenuOnPress } from '../menuOnPress';

const touch = ref(false);
const roomy = ref(true);

vi.mock('@/composables/useLayout', () => ({
  useTouchScreen: () => touch,
  useFits: () => ({ fits: roomy }),
}));

function menuOnPress(spacing: ChatDisplay['spacing']) {
  const display = computed(() => ({ ...chatDisplayDefaults, spacing }));

  return useMenuOnPress(ref(null), display);
}

describe('when a press on a chat line opens its menu', () => {
  beforeEach(() => {
    touch.value = false;
    roomy.value = true;
  });

  it('does not in a wide feed, where the buttons sit beside the text', () => {
    expect(menuOnPress('normal').value).toBe(false);
  });

  it('does when the feed gets too narrow for the buttons', () => {
    const opensMenu = menuOnPress('normal');

    roomy.value = false;

    expect(opensMenu.value).toBe(true);
  });

  it('does on a touch screen, however wide the feed', () => {
    touch.value = true;

    expect(menuOnPress('normal').value).toBe(true);
  });

  it('does with tight spacing, whose rows are lower than the buttons', () => {
    expect(menuOnPress('tight').value).toBe(true);
  });
});
