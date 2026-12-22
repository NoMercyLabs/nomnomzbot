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
import { get, list, minutesAgo } from './shape';

const day = 60 * 24;

// What the sample channel's viewers said on stream, oldest first like the numbers the bot hands out.
const sayings = [
  {
    text: 'it compiled on the first try, so I assume something is very wrong',
    by: 'crumb_tv',
    game: 'Software and Game Development',
    days: 41,
  },
  {
    text: 'I am not procrastinating, I am letting the idea marinate',
    by: 'daisy_plays',
    game: 'Just Chatting',
    days: 33,
  },
  {
    text: 'If the tests are green and the page is blank, we ship it as minimalism',
    by: 'toast_goblin',
    game: 'Software and Game Development',
    days: 27,
  },
  {
    text: 'One more tiny change and then we are done, said every stream ever',
    by: 'nite_owl22',
    game: 'Software and Game Development',
    days: 19,
  },
  {
    text: 'The bug was in the coffee the whole time',
    by: 'pixel_moth',
    game: 'Just Chatting',
    days: 12,
  },
  {
    text: 'Chat, never trust a Friday deploy, but also, deploy it',
    by: 'mod_kris',
    game: 'Software and Game Development',
    days: 5,
  },
] as const;

export const quoteIdOf = (position: number): string => `sample-quote-${position}`;

const quotes = sayings.map((saying, position) => ({
  id: quoteIdOf(position),
  number: position + 1,
  text: saying.text,
  quotedDisplayName: saying.by,
  contextGame: saying.game,
  quotedAt: minutesAgo(saying.days * day),
  createdAt: minutesAgo(saying.days * day),
  userId: 'sample-owner',
}));

export const quoteReplies: FakeReply[] = [get('/api/v1/quotes', list(quotes))];
