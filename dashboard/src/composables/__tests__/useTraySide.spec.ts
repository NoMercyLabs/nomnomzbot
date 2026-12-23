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

import { describe, expect, it, vi } from 'vitest';

import { useTraySide } from '@/composables/useTraySide';

function rowAt(top: number): HTMLElement {
  const list = document.createElement('div');

  list.dataset.virtualScroll = '';
  list.innerHTML = '<div data-row><div data-tray></div></div>';

  const row = list.querySelector<HTMLElement>('[data-row]')!;
  const tray = list.querySelector<HTMLElement>('[data-tray]')!;

  vi.spyOn(list, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, 100, 300, 400));
  vi.spyOn(row, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, top, 300, 40));
  vi.spyOn(tray, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, 0, 200, 36));

  return row;
}

describe('useTraySide', () => {
  it.each([
    { top: 100, below: true },
    { top: 135, below: true },
    { top: 136, below: false },
    { top: 300, below: false },
  ])('a row at $top hangs its tray below: $below', ({ top, below }) => {
    const side = useTraySide();
    const row = rowAt(top);

    row.addEventListener('focusin', side.place);

    row.dispatchEvent(new FocusEvent('focusin'));

    expect(side.below.value).toBe(below);
  });
});
