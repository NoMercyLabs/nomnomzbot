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

import { clapVerdict } from '../clap/clapVerdict';
import { findClap } from '../clap/findClap';

const sampleRate = 48_000;
const seconds = 6;

type Sound = (time: number) => number;

// The same noise on every run.
function noise(level: number): Sound {
  let seed = 7;

  return () => {
    seed = (seed * 16_807) % 2_147_483_647;

    return level * (seed / 1_073_741_823.5 - 1);
  };
}

function clap(at: number, level = 0.8): Sound {
  const rattle = noise(level);

  return (time) =>
    time < at
      ? 0
      : rattle(time) * Math.exp(-50 * (time - at));
}

function chord(time: number): number {
  const notes = [220, 277, 330];

  return notes.reduce((sum, note) => sum + 0.1 * Math.sin(2 * Math.PI * note * time), 0);
}

function chordFromTwo(time: number): number {
  return time < 2
    ? 0
    : chord(time);
}

function record(...sounds: readonly Sound[]): Float32Array {
  return new Float32Array(sampleRate * seconds).map((_, index) =>
    sounds.reduce((sum, sound) => sum + sound(index / sampleRate), 0));
}

function clapTime(samples: Float32Array): number {
  const search = findClap(samples, sampleRate);

  return search.found
    ? search.seconds
    : Number.NaN;
}

describe('finding the clap in the sound', () => {
  it.each([
    ['a quiet room', [noise(0.001), clap(3)]],
    ['a noisy room', [noise(0.05), clap(3)]],
    ['a room that echoes', [noise(0.001), clap(3), clap(3.06, 0.5)]],
    ['a room with a soft click before it', [noise(0.001), clap(1, 0.2), clap(3)]],
  ])('finds one clap in %s within 2 ms', (_room, sounds) => {
    const samples = record(...sounds);

    expect(Math.abs(clapTime(samples) - 3)).toBeLessThan(0.002);
  });

  it.each([
    ['silent', 'nothing to hear', [noise(0.001)]],
    ['noClap', 'only noise', [noise(0.1)]],
    ['noClap', 'music that plays on', [chord]],
    ['noClap', 'music that starts', [chordFromTwo]],
    ['several', 'two equal claps', [noise(0.001), clap(2), clap(4)]],
  ])('refuses with "%s" for %s', (reason, _sound, sounds) => {
    const samples = record(...sounds);

    expect(findClap(samples, sampleRate)).toEqual({ found: false, reason });
  });
});

describe('the delay that puts the sound on the picture', () => {
  const framesPerSecond = 60;

  it.each([
    ['too early', 2.9, 40, {
      kind: 'change',
      lateMs: -100,
      delayMs: 140,
    }],
    ['too late', 3.1, 40, {
      kind: 'change',
      lateMs: 100,
      delayMs: -60,
    }],
    ['within one frame', 3.016, 40, { kind: 'inSync', lateMs: 16 }],
    ['later than OBS can repair', 4.2, 0, {
      kind: 'soundTooLate',
      lateMs: 1200,
      pictureDelayMs: 1200,
    }],
    ['earlier than OBS can repair', 2, 19_500, { kind: 'soundTooEarly', lateMs: -1000 }],
  ])('the sound comes %s', (_words, soundSeconds, delayMs, verdict) => {
    expect(clapVerdict({
      soundSeconds,
      pictureSeconds: 3,
      framesPerSecond,
      delayMs,
    })).toEqual(verdict);
  });
});
