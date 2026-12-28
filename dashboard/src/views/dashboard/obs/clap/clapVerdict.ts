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

// The delays OBS accepts, in milliseconds (ObsSyncOffsetLimits.cs). A positive delay plays the sound later:
// OBS adds it to the time of the sound (libobs/obs-source.c, "in.timestamp += sync_offset").
export const soundDelayLimits = { minMs: -950, maxMs: 20_000 } as const;

export type ClapMeasure = {
  soundSeconds: number;
  pictureSeconds: number;
  framesPerSecond: number;
  // The delay the source had while OBS recorded the clap.
  delayMs: number;
};

// lateMs: how much later the sound comes than the picture; below zero the sound comes too early.
export type ClapVerdict =
  | { kind: 'inSync'; lateMs: number } |
  {
    kind: 'change';
    lateMs: number;
    delayMs: number;
  } |
  {
    kind: 'soundTooLate';
    lateMs: number;
    pictureDelayMs: number;
  } |
  { kind: 'soundTooEarly'; lateMs: number };

// The delay that puts the sound on the picture. One frame is the limit of what a picture can show.
export function clapVerdict(measure: ClapMeasure) {
  const late = (measure.soundSeconds - measure.pictureSeconds) * 1000;
  const lateMs = Math.round(late);

  if (Math.abs(late) <= 1000 / measure.framesPerSecond)
    return { kind: 'inSync', lateMs } as const satisfies ClapVerdict;

  const delayMs = Math.round(measure.delayMs - late);

  if (delayMs < soundDelayLimits.minMs) {
    return {
      kind: 'soundTooLate',
      lateMs,
      pictureDelayMs: -delayMs,
    } as const satisfies ClapVerdict;
  }

  if (delayMs > soundDelayLimits.maxMs)
    return { kind: 'soundTooEarly', lateMs } as const satisfies ClapVerdict;

  return {
    kind: 'change',
    lateMs,
    delayMs,
  } as const satisfies ClapVerdict;
}
