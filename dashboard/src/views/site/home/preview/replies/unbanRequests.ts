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
import { channelPath, get, list, minutesAgo } from './shape';

// Banned viewers asking to come back, as Twitch holds them. The text is what each one wrote.
const appeals = [
  {
    login: 'moss_wizard',
    text: 'I was spamming a link by accident when my cat walked on the keyboard. Sorry, chat!',
    ago: 35,
  },
  {
    login: 'tiny_comet',
    text: 'I argued with another viewer and I should have walked away. It will not happen again.',
    ago: 4 * 60,
  },
  {
    login: 'byte_baker',
    text: 'I did not know the rules about links. I read them now and I would love another go.',
    ago: 9 * 60,
  },
  {
    login: 'chat_fan99',
    text: 'I copied a message from another chat and I did not know it counted as spam. Sorry!',
    ago: 26 * 60,
  },
  {
    login: 'viewer_204',
    text: 'I have been a viewer for a long time. Please let me back in, I miss the Friday streams.',
    ago: 3 * 24 * 60,
  },
] as const;

const requests = appeals.map((appeal, position) => ({
  id: `sample-unban-request-${position}`,
  userId: `sample-viewer-${appeal.login}`,
  userLogin: appeal.login,
  userName: appeal.login,
  text: appeal.text,
  status: 'pending',
  createdAt: minutesAgo(appeal.ago),
}));

export const unbanRequestReplies: FakeReply[] = [
  get(`${channelPath}/moderation/unban-requests`, list(requests)),
];
