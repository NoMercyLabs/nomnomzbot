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

import { beforeAll, describe, expect, it } from 'vitest';

import { i18n } from '@/i18n';
import schemaEn from '@/i18n/schema/en.json';

import { actionTitle } from '../components/stepWords';

const words = {
  t: (key: string): string => i18n.global.t(key),
  te: (key: string): boolean => i18n.global.te(key),
};

describe('the name of the Discord message step', () => {
  beforeAll(() => {
    i18n.global.mergeLocaleMessage('en', schemaEn);
  });

  it('is the written name, not the made-up one from its type', () => {
    expect(actionTitle('send_discord_message', words)).toBe('Discord message');
  });
});
