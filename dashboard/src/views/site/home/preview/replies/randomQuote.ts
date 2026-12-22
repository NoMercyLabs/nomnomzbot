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

import type { FakeReply } from '../fakeApi';
import { get, minutesAgo, one } from './shape';

// The "Random quote" button always draws this one, so the page reads the same every time it is clicked.
const quote = {
  id: 'sample-quote-4',
  number: 4,
  text: 'The bug was in the coffee the whole time',
  quotedDisplayName: 'pixel_moth',
  contextGame: 'Just Chatting',
  quotedAt: minutesAgo(60 * 24 * 12),
  createdAt: minutesAgo(60 * 24 * 12),
  userId: 'sample-viewer-4',
} as const;

export const randomQuoteReplies: FakeReply[] = [
  get('/api/v1/quotes/random', one(quote)),
];
