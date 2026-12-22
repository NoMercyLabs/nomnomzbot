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
import { afterEach, describe, expect, it } from 'vitest';
import { h } from 'vue';

import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSub,
  DropdownMenuSubTrigger,
  DropdownMenuTrigger,
} from '..';

// Stoney 2026-10-21: "what works on desktop does not work for mobile". A finger needs 36 px; the desktop rows stay 32 px.
describe('a dropdown menu row on a phone', () => {
  afterEach(() => {
    document.body.innerHTML = '';
  });

  it('is at least 36 px tall for every kind of row, and unchanged from the tablet width up', async () => {
    const wrapper = mount(
      {
        render: () =>
          h(DropdownMenu, null, () => [
            h(DropdownMenuTrigger, { 'data-trigger': '' }, () => 'Open'),
            h(DropdownMenuContent, null, () => [
              h(DropdownMenuItem, null, () => 'Plain'),
              h(DropdownMenuCheckboxItem, { modelValue: true }, () => 'Checked'),
              h(DropdownMenuRadioGroup, { modelValue: 'a' }, () =>
                h(DropdownMenuRadioItem, { value: 'a' }, () => 'Radio')),
              h(DropdownMenuSub, null, () =>
                h(DropdownMenuSubTrigger, null, () => 'Submenu')),
            ]),
          ]),
      },
      { attachTo: document.body },
    );

    await wrapper.get('[data-trigger]').trigger('keydown', { key: 'Enter' });
    await flushPromises();

    const rows = document.body.querySelectorAll<HTMLElement>('[role^="menuitem"]');

    expect(rows).toHaveLength(4);

    rows.forEach((row) => {
      expect(row.className).toContain('max-md:min-h-9');
      expect(row.className).not.toMatch(/(^|\s)min-h-9/);
    });
  });

  it('shows the chevron only on an item that opens a panel, once, hidden from assistive tech', async () => {
    const wrapper = mount(
      {
        render: () =>
          h(DropdownMenu, null, () => [
            h(DropdownMenuTrigger, { 'data-trigger': '' }, () => 'Open'),
            h(DropdownMenuContent, null, () => [
              h(DropdownMenuItem, { 'data-testid': 'plain' }, () => 'Plain'),
              h(DropdownMenuItem, { 'data-testid': 'panel', opensPanel: true }, () => 'Panel'),
            ]),
          ]),
      },
      { attachTo: document.body },
    );

    await wrapper.get('[data-trigger]').trigger('keydown', { key: 'Enter' });
    await flushPromises();

    const plain = document.body.querySelector('[data-testid="plain"]');
    const panel = document.body.querySelector('[data-testid="panel"]');

    expect(plain?.querySelector('[data-slot="dropdown-menu-item-chevron"]')).toBeNull();
    expect(panel?.querySelectorAll('[data-slot="dropdown-menu-item-chevron"]')).toHaveLength(1);
    expect(panel?.querySelector('[data-slot="dropdown-menu-item-chevron"]')?.getAttribute('aria-hidden')).toBe('true');
  });

  // Stoney 2026-12-22, chat menu screenshot: "these are not extending the width correctly".
  it('keeps the room for a check only on a checkbox row that shows a check', async () => {
    const wrapper = mount(
      {
        render: () =>
          h(DropdownMenu, null, () => [
            h(DropdownMenuTrigger, { 'data-trigger': '' }, () => 'Open'),
            h(DropdownMenuContent, null, () => [
              h(DropdownMenuCheckboxItem, { 'data-testid': 'check' }, () => 'Check'),
              h(DropdownMenuCheckboxItem, { 'data-testid': 'panel', opensPanel: true }, () => 'Panel'),
            ]),
          ]),
      },
      { attachTo: document.body },
    );

    await wrapper.get('[data-trigger]').trigger('keydown', { key: 'Enter' });
    await flushPromises();

    const check = document.body.querySelector('[data-testid="check"]');
    const panel = document.body.querySelector('[data-testid="panel"]');

    expect(check?.className).toContain('pr-8');
    expect(panel?.className).toContain('pr-2');
    expect(panel?.className).not.toContain('pr-8');
  });
});
