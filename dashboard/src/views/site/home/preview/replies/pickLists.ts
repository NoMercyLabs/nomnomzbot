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

// Each list is one {list.pick.<name>} helper in a command or an event response.
const lists = [
  {
    name: 'hype-lines',
    description: 'Cheers for a big moment on stream',
    items: [
      'Let\'s go!',
      'Hype train incoming!',
      'Chat, we are cooking now!',
      'That was smooth, crumb crew!',
    ],
    ageDays: 19,
  },
  {
    name: 'snack-menu',
    description: 'What the streamer eats on a long stream',
    items: ['Toast with jam', 'Cheese crackers', 'A very large cookie', 'Apple slices', 'Tea'],
    ageDays: 14,
  },
  {
    name: 'game-night-picks',
    description: 'Games chat can vote on for Friday',
    items: ['Cozy farm sim', 'Pixel dungeon crawler', 'Co-op puzzle night', 'Racing with friends'],
    ageDays: 9,
  },
  {
    name: 'welcome-back',
    description: 'Greetings for a viewer who returns after a while',
    items: [
      'Welcome back, we saved you a seat!',
      'Look who is here again!',
      'The couch missed you.',
    ],
    ageDays: 5,
  },
  {
    name: 'bug-excuses',
    description: 'Friendly reasons the code did not work',
    items: ['It worked on my machine', 'The cat touched the keyboard', 'Cosmic rays'],
    ageDays: 2,
  },
] as const;

const pickLists = lists.map((item, index) => ({
  id: `sample-picklist-${index}`,
  name: item.name,
  description: item.description,
  items: item.items,
  createdAt: minutesAgo(day * item.ageDays),
  updatedAt: minutesAgo(day * (item.ageDays - 1)),
}));

export const pickListReplies: FakeReply[] = [
  get('/api/v1/picklists', list(pickLists)),
];
