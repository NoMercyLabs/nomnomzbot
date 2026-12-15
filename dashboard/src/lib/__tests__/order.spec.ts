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

import { byText, compareText, highestFirst, newestFirst, sortedByText } from '../order';

describe('text order', () => {
  it('ignores case', () => {
    expect(sortedByText(['banana', 'Apple', 'cherry'], (word) => word, 'en')).toEqual(['Apple', 'banana', 'cherry']);
  });

  it('ignores accents', () => {
    expect(compareText('Élan', 'elan', 'en')).toBe(0);
    expect(sortedByText(['Zoo', 'Émile', 'Eve'], (word) => word, 'en')).toEqual(['Eve', 'Émile', 'Zoo']);
  });

  it('reads numbers as numbers', () => {
    expect(sortedByText(['Item 10', 'Item 2', 'Item 1'], (word) => word, 'en')).toEqual(['Item 1', 'Item 2', 'Item 10']);
  });

  it('orders by the text a row gives and leaves the input alone', () => {
    const rows = [{ name: 'b' }, { name: 'a' }];

    expect(sortedByText(rows, (row) => row.name, 'en').map((row) => row.name)).toEqual(['a', 'b']);
    expect(rows.map((row) => row.name)).toEqual(['b', 'a']);
    expect([...rows].sort(byText((row) => row.name, 'en')).map((row) => row.name)).toEqual(['a', 'b']);
  });

  it('sorts in the rules of the given language', () => {
    expect(sortedByText(['z', 'ä', 'a'], (word) => word, 'sv')).toEqual(['a', 'z', 'ä']);
    expect(sortedByText(['z', 'ä', 'a'], (word) => word, 'de')).toEqual(['a', 'ä', 'z']);
  });
});

describe('time and number order', () => {
  it('puts the newest first and a missing time last', () => {
    const rows = [
      { at: '2026-01-01T00:00:00Z' },
      { at: null },
      { at: '2026-03-01T00:00:00Z' },
      { at: undefined },
    ];

    expect([...rows].sort(newestFirst((row) => row.at)).map((row) => row.at ?? 'none'))
      .toEqual(['2026-03-01T00:00:00Z', '2026-01-01T00:00:00Z', 'none', 'none']);
  });

  it('puts the highest number first', () => {
    expect([...[3, 10, 7]].sort(highestFirst((value) => value))).toEqual([10, 7, 3]);
  });
});
