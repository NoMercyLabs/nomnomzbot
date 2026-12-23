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

import { withoutTrackers } from '../trackers';

const track = 'https://open.spotify.com/track/059sONalAfYqzIICi4Ti6R';

describe('links leave without their trackers', () => {
  it.each([
    // The link Stoney sent on 2026-12-23.
    [
      `!sr ${track}?si=uCsSNrBFRDC&utm_source=copy-link&sci=spotify%3Acard-config%3A5F0L`,
      `!sr ${track}`,
    ],
    ['https://youtu.be/dQw4w9WgXcQ?si=abc&t=43', 'https://youtu.be/dQw4w9WgXcQ?t=43'],
    [
      'https://www.youtube.com/watch?v=abc&list=PL1&index=2&pp=x&feature=share',
      'https://www.youtube.com/watch?v=abc&list=PL1&index=2',
    ],
    ['https://x.com/a/status/1?s=20&t=abc', 'https://x.com/a/status/1'],
    ['https://www.instagram.com/p/a/?igsh=1&img_index=2', 'https://www.instagram.com/p/a/?img_index=2'],
    ['https://example.com/a?utm_medium=x#part', 'https://example.com/a#part'],
  ])('cleans %s', (typed, sent) => {
    expect(withoutTrackers(typed)).toBe(sent);
  });

  it('cleans every link and keeps the words and marks around them', () => {
    const typed = `hey (${track}?si=a), and https://youtu.be/b?si=c!`;

    expect(withoutTrackers(typed)).toBe(`hey (${track}), and https://youtu.be/b!`);
  });

  it.each([
    'no link, just s=1&t=2 and ?si=3',
    'https://example.com/?s=search&t=2&si=5',
    'https://example.com/a?token=a%2Fb&x&q=a+b#si=1',
    'https://www.amazon.nl/dp/B08N5WRWNW?tag=stoney-21',
    'https://open.spotify.com/playlist/a?pt=invite',
    'https://notx.com/a?s=20',
    'https://example.com/#/page?fbclid=1',
  ])('leaves %s exactly as typed', (typed) => {
    expect(withoutTrackers(typed)).toBe(typed);
  });
});
