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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';
import { h } from 'vue';

import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { i18n } from '@/i18n';

// The mark of the panel around the group: RowGroup drops its own box while it stands under one.
function markAround(props: Record<string, boolean>): string | null {
  const wrapper = mount(PanelCard, {
    props: { title: 'Timers', ...props },
    slots: { default: () => h(RowGroup, { 'data-group': '' }, () =>
      h('p', 'a row')) },
    global: { plugins: [i18n] },
  });
  const panel = wrapper.get('[data-group]').element.closest('[data-panel-rows]');

  return panel?.getAttribute('data-panel-rows') ?? null;
}

// WP-UI-60: a list in a panel was a box in a box, and its text started right of the panel's title.
describe('a row group in a panel', () => {
  it('stands under the mark of the panel body, which tells how far the body is padded', () => {
    expect(markAround({})).toBe('list');
    expect(markAround({ pad: true })).toBe('pad');
  });

  it('keeps its own box where no panel frames it', () => {
    expect(markAround({ bare: true })).toBeNull();
    expect(markAround({ headless: true })).toBeNull();
  });
});
