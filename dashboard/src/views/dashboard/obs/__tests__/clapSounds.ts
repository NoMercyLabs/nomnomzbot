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

// Made-up sounds of a room, for the tests of the clap test.
export const sampleRate = 48_000;

const seconds = 6;

export type Sound = (time: number) => number;

// The same noise on every run.
export function noise(level: number): Sound {
  let seed = 7;

  return () => {
    seed = (seed * 16_807) % 2_147_483_647;

    return level * (seed / 1_073_741_823.5 - 1);
  };
}

export function clap(at: number, level = 0.8): Sound {
  const rattle = noise(level);

  return (time) =>
    time < at
      ? 0
      : rattle(time) * Math.exp(-50 * (time - at));
}

export function record(...sounds: readonly Sound[]): Float32Array<ArrayBuffer> {
  return new Float32Array(sampleRate * seconds).map((_, index) =>
    sounds.reduce((sum, sound) => sum + sound(index / sampleRate), 0));
}
