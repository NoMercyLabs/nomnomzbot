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
import { describe, expect, it } from 'vitest';

import { adminNav } from '../adminNavigation';
import { dashboardNav, type NavGroup } from '../navigation';
import { settingsNav } from '../settingsNavigation';

// The way back out of a sidebar is one repeated arrow by design, so it stays out of the count.
function sharedIcons(groups: readonly NavGroup[]): string[] {
  const owners = new Map<unknown, string>();
  const shared: string[] = [];

  for (const group of groups) {
    for (const entry of group.entries.filter((candidate) => !candidate.back)) {
      const owner = owners.get(entry.icon);

      if (owner === undefined) {
        owners.set(entry.icon, entry.route);
      } else {
        shared.push(`${entry.route} shares its icon with ${owner}`);
      }
    }
  }

  return shared;
}

describe('the sidebar icons', () => {
  it.each([
    ['dashboard', dashboardNav],
    ['admin', adminNav],
    ['settings', settingsNav],
  ])('gives every %s page its own icon', (_name, groups) => {
    expect(sharedIcons(groups)).toEqual([]);
  });
});
