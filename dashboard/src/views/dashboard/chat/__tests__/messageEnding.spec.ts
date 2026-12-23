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

import { splitEnding } from '../messageEnding';

describe('the ending a message keeps on one line', () => {
  it('is its last three words, and no character is lost', () => {
    expect(splitEnding('that one last jump was all mine')).toEqual({
      start: 'that one last jump ',
      ending: 'was all mine',
    });
  });

  it.each([
    ['a message of three words', 'was all mine'],
    ['one word', 'ok'],
    ['no words', ''],
    ['an ending wider than a narrow feed', 'look at https://example.com/a/very/long/address right now'],
  ])('is empty for %s', (_, text) => {
    expect(splitEnding(text)).toEqual({
      start: text,
      ending: '',
    });
  });
});
