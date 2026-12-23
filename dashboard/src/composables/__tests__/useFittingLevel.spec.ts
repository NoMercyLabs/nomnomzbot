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

import { flushPromises, mount } from '@vue/test-utils';
import { defineComponent, h, useTemplateRef } from 'vue';
import { describe, expect, it, vi } from 'vitest';

import { useFittingLevel } from '../useFittingLevel';

// A row 300px wide whose content is 500px at level 0 and 100px narrower at each level.
function mountRow(highest: number) {
  vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(300);

  vi.spyOn(HTMLElement.prototype, 'scrollWidth', 'get').mockImplementation(function (this: HTMLElement) {
    return 500 - 100 * Number(this.dataset.level);
  });

  return mount(defineComponent({
    setup() {
      const row = useTemplateRef<HTMLElement>('row');
      const level = useFittingLevel(row, () => highest, () => highest);

      return () =>
        h('div', {
          ref: 'row',
          'data-level': level.value,
        });
    },
  }));
}

describe('useFittingLevel', () => {
  it('stops at the first level where the content fits the row', async () => {
    Object.defineProperty(document, 'fonts', {
      configurable: true,
      value: { ready: Promise.resolve() },
    });

    const row = mountRow(5);

    await flushPromises();

    expect(row.attributes('data-level')).toBe('2');
  });

  it('never passes the highest level the row has', async () => {
    const row = mountRow(1);

    await flushPromises();

    expect(row.attributes('data-level')).toBe('1');
  });
});
