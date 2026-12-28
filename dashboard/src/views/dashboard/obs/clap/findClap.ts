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

// silent: nothing to hear. noClap: there is sound, but nothing short and sharp. several: no single winner.
export type ClapRefusal = 'silent' | 'noClap' | 'several';

export type ClapSearch =
  | { found: true; seconds: number } |
  { found: false; reason: ClapRefusal };

type Burst = {
  block: number;
  loudness: number;
};

// The sound is judged in blocks of 5 ms: the length of the sharp part of a clap.
const blocksPerSecond = 200;
const silentLoudness = 0.003;
// A clap is this many times louder than the 100 ms before it.
const sharpRise = 5;
const blocksBefore = 20;
// The rise can start in the block before the loud one, so that block does not count as background.
const blocksOfAttack = 2;
// A room echoes, so what follows within 100 ms is the same clap. After 150 to 250 ms a clap is gone.
const blocksOfEcho = 20;
const goneFrom = 30;
const goneUntil = 50;
const goneBelow = 1 / 3;
// A second burst this strong, next to the strongest, leaves no winner.
const rivalFrom = 0.5;
// The clap starts at the first sample that reaches this part of its peak, which stays above the noise.
const startLevel = 0.35;

function loudnessOf(samples: Float32Array): number {
  const energy = samples.reduce((sum, sample) => sum + sample * sample, 0);

  return Math.sqrt(energy / Math.max(1, samples.length));
}

function average(values: Float32Array): number {
  return values.reduce((sum, value) => sum + value, 0) / Math.max(1, values.length);
}

function loudnessPerBlock(samples: Float32Array, blockSize: number): Float32Array {
  const blocks = new Float32Array(Math.floor(samples.length / blockSize));

  return blocks.map((_, block) => {
    const start = block * blockSize;

    return loudnessOf(samples.subarray(start, start + blockSize));
  });
}

function burstAt(blocks: Float32Array, block: number): Burst | null {
  const before = average(blocks.subarray(block - blocksBefore, block - blocksOfAttack));
  const loud = blocks[block] ?? 0;

  if (loud < silentLoudness || loud < before * sharpRise)
    return null;

  const loudness = Math.max(...blocks.subarray(block, block + blocksOfEcho));
  const after = blocks.subarray(block + goneFrom, block + goneUntil);
  const isGone = after.length > 0 && average(after) < loudness * goneBelow;

  return isGone
    ? { block, loudness }
    : null;
}

function burstsIn(blocks: Float32Array): Burst[] {
  const bursts: Burst[] = [];
  let block = blocksBefore;

  while (block < blocks.length) {
    const burst = burstAt(blocks, block);

    if (burst) {
      bursts.push(burst);
      block += blocksOfEcho;
    } else {
      block += 1;
    }
  }

  return bursts;
}

function startOf(samples: Float32Array, burst: Burst, blockSize: number): number {
  const from = (burst.block - 1) * blockSize;
  const part = samples.subarray(from, from + blocksOfEcho * blockSize);
  const peak = part.reduce((highest, sample) => Math.max(highest, Math.abs(sample)), 0);

  return from + part.findIndex((sample) => Math.abs(sample) >= peak * startLevel);
}

// Finds the one clap in a recording, in seconds from its start, or says why there is no clear one.
export function findClap(samples: Float32Array, sampleRate: number) {
  const blockSize = Math.round(sampleRate / blocksPerSecond);
  const blocks = loudnessPerBlock(samples, blockSize);

  if (blocks.every((loudness) => loudness < silentLoudness))
    return { found: false, reason: 'silent' } as const satisfies ClapSearch;

  const [clap, rival] = burstsIn(blocks).sort((first, second) => second.loudness - first.loudness);

  if (!clap)
    return { found: false, reason: 'noClap' } as const satisfies ClapSearch;

  if (rival && rival.loudness >= clap.loudness * rivalFrom)
    return { found: false, reason: 'several' } as const satisfies ClapSearch;

  const start = startOf(samples, clap, blockSize);

  return { found: true, seconds: start / sampleRate } as const satisfies ClapSearch;
}
