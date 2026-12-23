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
import { useTrayInRow } from '../trayPlace';

const phone = ref(false);
const roomy = ref(true);

vi.mock('@/composables/useLayout', () => ({
  usePhone: () => phone,
  useFits: () => ({ fits: roomy }),
}));

function trayInRow(spacing: ChatDisplay['spacing']) {
  const display = computed(() => ({ ...chatDisplayDefaults, spacing }));

  return useTrayInRow(ref(null), display);
}

describe('where the buttons of a chat line open', () => {
  beforeEach(() => {
    phone.value = false;
    roomy.value = true;
  });

  it('is the free strip beside the text in a wide feed', () => {
    expect(trayInRow('normal').value).toBe(false);
  });

  it('moves into the row when the feed gets too narrow for the strip', () => {
    const inRow = trayInRow('normal');

    roomy.value = false;

    expect(inRow.value).toBe(true);
  });

  it('is the row on a phone, however wide the feed', () => {
    phone.value = true;

    expect(trayInRow('normal').value).toBe(true);
  });

  it('is the row with tight spacing, whose rows are lower than the buttons', () => {
    expect(trayInRow('tight').value).toBe(true);
  });
});
