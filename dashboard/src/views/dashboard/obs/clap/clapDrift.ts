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

const minuteMs = 60_000;
const hourMs = 60 * minuteMs;

// Claps of one unchanged setup came out up to 80 ms apart on a real OBS (32.2, slow PC). A person can also pick the
// picture beside the right one, so one frame is added.
const clapNoiseMs = 80;

// In half an hour a drift of about 200 ms per hour grows above that noise. A smaller one needs a longer wait.
const shortestMs = 30 * minuteMs;

// Longer than a stream: by then too much has changed to blame the difference on drift.
const longestMs = 12 * hourMs;

// What is kept of one clap test to compare a later one with.
export type ClapMark = {
  at: number;
  // How much later the sound came than the picture, with the delay that was set then.
  lateMs: number;
  delayMs: number;
  framesPerSecond: number;
  // The pictures OBS has made since it started.
  obsFrames: number;
};

type DriftFinding =
  | { kind: 'first' | 'tooOld' | 'restarted' | 'tooSoon'; waitMinutes: number } |
  // movedMs and perHourMs: above zero the sound comes later and later, below zero earlier and earlier.
  {
    kind: 'steady';
    movedMs: number;
    minutes: number;
  } |
  {
    kind: 'drift';
    movedMs: number;
    minutes: number;
    perHourMs: number;
  };

// start: the clap to compare the next one with.
export type DriftAnswer = DriftFinding & { start: ClapMark };

// The sound against the picture as it was before the delay, so another delay is no drift.
function gapOf(mark: ClapMark): number {
  return mark.lateMs - mark.delayMs;
}

// OBS counts its pictures from its start, so a count that is too short for the time between means a new start.
// With another frame rate the count says nothing about the time.
function isSameRun(earlier: ClapMark, later: ClapMark): boolean {
  const runMs = later.obsFrames / later.framesPerSecond * 1000;

  return earlier.framesPerSecond === later.framesPerSecond && runMs >= later.at - earlier.at;
}

// The whole minutes until a clap can be compared with this one. Null when it is too old for that.
export function minutesToWait(start: ClapMark, now: number): number | null {
  const age = now - start.at;

  if (age > longestMs)
    return null;

  const left = Math.max(0, shortestMs - age);

  return Math.ceil(left / minuteMs);
}

function startOver(kind: 'first' | 'tooOld' | 'restarted' | 'tooSoon', later: ClapMark) {
  return {
    kind,
    waitMinutes: shortestMs / minuteMs,
    start: later,
  } as const satisfies DriftAnswer;
}

// Tells a fixed delay from sound that slowly runs away, from two clap tests of the same source.
export function compareClaps(earlier: ClapMark | null, later: ClapMark) {
  if (earlier === null)
    return startOver('first', later);

  const waitMinutes = minutesToWait(earlier, later.at);

  if (waitMinutes === null)
    return startOver('tooOld', later);

  if (!isSameRun(earlier, later))
    return startOver('restarted', later);

  const moved = gapOf(later) - gapOf(earlier);
  const isNoise = Math.abs(moved) <= clapNoiseMs + 1000 / later.framesPerSecond;

  // A jump in a short time is most likely something the person changed, so the old clap is no start any more.
  if (waitMinutes > 0 && !isNoise)
    return startOver('tooSoon', later);

  if (waitMinutes > 0) {
    return {
      kind: 'tooSoon',
      waitMinutes,
      start: earlier,
    } as const satisfies DriftAnswer;
  }

  const age = later.at - earlier.at;
  const found = { movedMs: Math.round(moved), minutes: Math.round(age / minuteMs) };

  // The oldest clap stays the start of a steady one: the longer the time, the smaller the drift it shows.
  return isNoise
    ? {
      kind: 'steady',
      ...found,
      start: earlier,
    } as const satisfies DriftAnswer
    : {
      kind: 'drift',
      ...found,
      perHourMs: Math.round(moved / age * hourMs),
      start: later,
    } as const satisfies DriftAnswer;
}
