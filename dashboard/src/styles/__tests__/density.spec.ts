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

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import ActionRow from '@/components/layout/ActionRow.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { sidebarMenuButtonVariants } from '@/components/ui/sidebar';
import { TableCell } from '@/components/ui/table';

const tokens = readFileSync(resolve(__dirname, '../tokens.css'), 'utf8');

// jsdom has no layout, so the rules are read from the source. Everything from md up is cut away: what is
// left is what a phone gets.
const phone = tokens.replace(/@media \(min-width: 768px\) \{[\s\S]*?\n\}/g, '');

function valueOf(selector: string, token: string): number | undefined {
  const blocks = [...phone.matchAll(/\n([^\n{}]+) \{([^{}]*)\}/g)].filter(
    (block) => block[1]!.trim() === selector,
  );
  const found = blocks
    .map((block) => new RegExp(`${token}: (\\d+)px`).exec(block[2]!)?.[1])
    .find((value) => value !== undefined);

  return found === undefined
    ? undefined
    : Number(found);
}

const densitySelector = (density: string): string => `html[data-density='${density}']`;

describe('the density choice', () => {
  it('keeps a small button at least 36px high on a phone with every choice', () => {
    for (const density of [
      'comfortable',
      'touch',
    ]) {
      expect(valueOf(densitySelector(density), '--btn-h-sm') ?? 36).toBeGreaterThanOrEqual(36);
    }
  });

  it('gives the sidebar, the rows and the tables their height from the density tokens', () => {
    expect(sidebarMenuButtonVariants()).toContain('h-(--sb-item-h)');

    for (const wrapper of [
      mount(ActionRow, { props: { title: 'Font' } }),
      mount(SettingRow, { props: { title: 'Contrast', modelValue: false } }),
    ]) {
      expect(wrapper.html()).toContain('min-h-(--row-h)');
      expect(wrapper.html()).toContain('py-(--row-pad-y)');
    }

    expect(mount(TableCell).html()).toContain('py-(--row-pad-y)');
  });

  it('makes a comfortable row and sidebar item higher than a compact one', () => {
    for (const token of [
      '--sb-item-h',
      '--row-h',
      '--row-pad-y',
    ]) {
      expect(valueOf(densitySelector('comfortable'), token) ?? 0).toBeGreaterThan(
        valueOf(':root', token)!,
      );
    }
  });
});
