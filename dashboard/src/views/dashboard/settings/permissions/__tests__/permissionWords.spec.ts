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

// Every permission key of the bot, in the page that the docs build writes from the bot's own list.
import KEYS_PAGE from '../../../../../../../docs-site/src/content/reference/en/settings/permission-keys.mdx?raw';
import { actionNameSlug, areaOf } from '../actionArea';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

const rows = Array.from(KEYS_PAGE.matchAll(/^\| `([^`]+)`/gm));
const keys = rows.map((row) => row[1] ?? '');

const languages = [
  { language: 'en', words: en.dashboard.settings.permissions },
  { language: 'nl', words: nl.dashboard.settings.permissions },
];

describe('the words of the permissions screen', () => {
  it('reads the keys from the page', () => {
    expect(keys).toContain('roles:manage');
  });

  it.each(languages)('names every permission, its meaning and its area in $language', ({ words }) => {
    expect(keys.filter((key) => !(actionNameSlug(key) in words.action))).toEqual([]);
    expect(keys.filter((key) => !(actionNameSlug(key) in words.about))).toEqual([]);
    expect(keys.filter((key) => !(areaOf(key) in words.area))).toEqual([]);
  });
});
