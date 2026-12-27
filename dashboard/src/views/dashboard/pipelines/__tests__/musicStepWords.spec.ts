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
import schemaNl from '@/i18n/schema/nl.json';

import { fieldLabel, optionLabel } from '../components/stepWords';

const words = {
  t: (key: string): string => i18n.global.t(key),
  te: (key: string): boolean => i18n.global.te(key),
};

// The names the music actions send (MusicControlActions.cs): the seek field and the repeat choices.
const repeatChoices = [
  'off',
  'track',
  'context',
] as const;

describe('the words of the music steps', () => {
  beforeAll(() => {
    i18n.global.mergeLocaleMessage('en', schemaEn);
    i18n.global.mergeLocaleMessage('nl', schemaNl);
  });

  it('names the seek position and the repeat choices', () => {
    const shown = repeatChoices.map((choice) =>
      optionLabel(choice, words));

    expect(fieldLabel('positionSeconds', words)).toBe('Position (seconds)');

    expect(shown).toEqual([
      'Off',
      'This song',
      'Playlist or album',
    ]);
  });

  it('has Dutch names for them too', () => {
    const dutch = schemaNl.pipelineOption;

    expect(schemaNl.pipelineField.positionSeconds).toBe('Positie (seconden)');

    expect(repeatChoices.map((choice) =>
      dutch[choice])).toEqual([
      'Uit',
      'Dit nummer',
      'Afspeellijst of album',
    ]);
  });
});
