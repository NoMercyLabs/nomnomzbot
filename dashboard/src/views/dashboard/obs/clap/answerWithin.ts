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

import { promiseTimeout } from '@vueuse/core';

// The bot itself gives up on OBS after 15 seconds at most, so nothing useful comes later than this.
export const longestWaitMs = 20_000;

// The answer, or null when it takes too long: no step of the clap test may wait forever.
export function answerWithin<T>(answer: Promise<T>): Promise<T | null> {
  const tooLate = promiseTimeout(longestWaitMs).then(() => null);

  return Promise.race([answer, tooLate]);
}
