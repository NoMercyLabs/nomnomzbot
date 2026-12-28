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

import { compareClaps, type ClapMark } from '../clap/clapDrift';

const minuteMs = 60_000;

// OBS runs for an hour at the first clap.
const earlier = {
  at: Date.UTC(2026, 11, 28, 14),
  lateMs: 20,
  delayMs: 40,
  framesPerSecond: 60,
  obsFrames: 60 * 3600,
} as const satisfies ClapMark;

// A clap in the same run of OBS, so its count of pictures goes on.
function clapAfter(minutes: number, changes: Partial<ClapMark>) {
  return {
    ...earlier,
    at: earlier.at + minutes * minuteMs,
    obsFrames: earlier.obsFrames + minutes * 60 * 60,
    ...changes,
  } as const satisfies ClapMark;
}

describe('two clap tests of the same source', () => {
  it('the first clap is the start, and the next one is worth it in 30 minutes', () => {
    expect(compareClaps(null, earlier)).toEqual({
      kind: 'first',
      waitMinutes: 30,
      start: earlier,
    });
  });

  it.each([
    ['later', 320, 300, 200],
    ['earlier', -280, -300, -200],
  ])('sound that comes %s and later drifts, with the speed per hour', (_, lateMs, movedMs, perHourMs) => {
    const later = clapAfter(90, { lateMs });

    expect(compareClaps(earlier, later)).toEqual({
      kind: 'drift',
      movedMs,
      minutes: 90,
      perHourMs,
      start: later,
    });
  });

  it('a delay that was changed between the two is no drift', () => {
    const later = clapAfter(60, { lateMs: 320, delayMs: 340 });

    expect(compareClaps(earlier, later)).toEqual({
      kind: 'steady',
      movedMs: 0,
      minutes: 60,
      start: earlier,
    });
  });

  it.each([
    // 80 ms of noise and one frame: 96.7 ms at 60 frames per second.
    [96, 'steady'],
    [97, 'drift'],
  ])('a move of %i ms is "%s"', (moved, kind) => {
    const later = clapAfter(60, { lateMs: earlier.lateMs + moved });

    expect(compareClaps(earlier, later).kind).toBe(kind);
  });

  it('says how long to wait when the claps are too close, and keeps the first one', () => {
    const later = clapAfter(12, {});

    expect(compareClaps(earlier, later)).toEqual({
      kind: 'tooSoon',
      waitMinutes: 18,
      start: earlier,
    });
  });

  it.each([
    ['a big jump within minutes', 'tooSoon', clapAfter(5, { lateMs: 400 })],
    ['an earlier clap from yesterday', 'tooOld', clapAfter(24 * 60, { lateMs: 400 })],
    ['a new start of OBS', 'restarted', clapAfter(60, { lateMs: 400, obsFrames: 60 * 600 })],
    ['another frame rate', 'restarted', clapAfter(60, { lateMs: 400, framesPerSecond: 30 })],
  ])('starts over after %s', (_, kind, later) => {
    expect(compareClaps(earlier, later)).toEqual({
      kind,
      waitMinutes: 30,
      start: later,
    });
  });
});
