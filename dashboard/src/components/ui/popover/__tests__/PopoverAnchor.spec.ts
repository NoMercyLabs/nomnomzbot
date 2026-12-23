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
import { type Component, h } from 'vue';

import { Input } from '@/components/ui/input';
import { Popover, PopoverAnchor } from '@/components/ui/popover';
import { Textarea } from '@/components/ui/textarea';

function slotOf(field: Component, tag: string): string | undefined {
  const anchored = () =>
    h(PopoverAnchor, { asChild: true }, () =>
      h(field));
  const wrapper = mount(Popover, { slots: { default: anchored } });

  return wrapper.get(tag).attributes('data-slot');
}

// The shared field look (height, radius, background) is keyed on data-slot in styles/frame.css.
describe('a field that anchors a popover', () => {
  it('keeps the slot that gives an input its look', () => {
    expect(slotOf(Input, 'input')).toBe('input');
  });

  it('keeps the slot that gives a text area its look', () => {
    expect(slotOf(Textarea, 'textarea')).toBe('textarea');
  });
});
