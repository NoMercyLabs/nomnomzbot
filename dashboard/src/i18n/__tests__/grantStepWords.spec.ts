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

import en from '../schema/en.json';
import nl from '../schema/nl.json';

const languages = [
  {
    language: 'English',
    words: en,
    mentioned: /Blank targets the viewer mentioned/,
  },
  {
    language: 'Dutch',
    words: nl,
    mentioned: /kijker .*genoemd/,
  },
];

describe.each(languages)('the $language words of the steps that give or take access', ({ words, mentioned }) => {
  it('name what the permission steps hand out, not links', () => {
    expect(words.pipelineBlock.permit).not.toMatch(/link/i);
    expect(words.pipelineBlock.unpermit).not.toMatch(/link/i);
  });

  it.each(['permit', 'unpermit', 'whitelist', 'unwhitelist'] as const)(
    'say that a blank person on the %s step is the mentioned viewer',
    (step) => {
      expect(words.pipeline[step].target_variable.help).toMatch(mentioned);
    },
  );
});
