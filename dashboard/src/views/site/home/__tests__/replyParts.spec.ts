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

import { replyParts } from '../components/replyParts';

describe('the parts of a command reply', () => {
  it('cuts a reply into its plain text and its helpers, in order', () => {
    expect(replyParts('{user.name} bonks {target.name}! Bonks so far: {count.bonks}')).toEqual([
      { text: '{user.name}', helper: 'user.name' },
      { text: ' bonks ' },
      { text: '{target.name}', helper: 'target.name' },
      { text: '! Bonks so far: ' },
      { text: '{count.bonks}', helper: 'count.bonks' },
    ]);
  });

  it('puts the filled value in place of each helper and still names the helper', () => {
    const values = new Map([['user.name', 'pixel_fox'], ['count.bonks', '315']]);
    const filled = replyParts('{user.name}: {count.bonks}', (helper) =>
      values.get(helper) ?? '');

    expect(filled).toEqual([
      { text: 'pixel_fox', helper: 'user.name' },
      { text: ': ' },
      { text: '315', helper: 'count.bonks' },
    ]);
  });

  it('keeps a helper with a choice in it whole', () => {
    expect(replyParts('still {target.verb:has|have} no idea')).toEqual([
      { text: 'still ' },
      { text: '{target.verb:has|have}', helper: 'target.verb:has|have' },
      { text: ' no idea' },
    ]);
  });

  it('gives a reply without helpers back as one piece of text', () => {
    expect(replyParts('Hello chat')).toEqual([{ text: 'Hello chat' }]);
  });
});
