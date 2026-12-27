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

import { afterEach, describe, expect, it } from 'vitest';

import { i18n, setLocale } from '@/i18n';

import { matchesSearch, searchedPages } from '../useSettingsSearch';

function found(query: string): string[] {
  return searchedPages
    .filter((entry) => matchesSearch(entry, query))
    .map((entry) => entry.route.replace('dashboard-settings-', ''))
    .sort();
}

afterEach(() => setLocale('en'));

describe('the settings search', () => {
  it('leaves the pages about bans when a person types "ban"', () => {
    expect(found('ban')).toEqual(['banned', 'blocked-terms', 'escalation', 'federation', 'unban-requests']);
  });

  it('needs every typed word', () => {
    expect(found('delete channel')).toEqual(['channel-management']);
  });

  it('finds a page by its Dutch and its English words in Dutch', async () => {
    await setLocale('nl');

    expect(found('reclame')).toEqual(['ad-scheduler']);
    expect(found('commercial')).toEqual(['ad-scheduler']);
  });

  it('has search words for every page it looks through', () => {
    const without = searchedPages
      .filter((entry) => !i18n.global.te(`frame.navSearch.${entry.label}`))
      .map((entry) => entry.label);

    expect(without).toEqual([]);
  });
});
