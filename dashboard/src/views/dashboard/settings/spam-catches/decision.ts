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

import type { SpamDetection } from '@/api/spamCatches';

// What the bot decided about a message, as the page says it.
type Decision = 'watched' | 'marked' | 'deleted' | 'punished';

const DECISIONS = {
  None: 'watched',
  Flag: 'marked',
  DeleteAndQueue: 'deleted',
  DeleteAndEscalate: 'punished',
} as const satisfies Record<SpamDetection['outcome'], Decision>;

// A channel that only watches records what the bot would have done; nothing happened to the message or the viewer.
export function decisionOf(detection: SpamDetection): Decision {
  return detection.wasDryRun
    ? 'watched'
    : DECISIONS[detection.outcome];
}
