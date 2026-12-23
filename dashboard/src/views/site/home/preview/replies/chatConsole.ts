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
import { avatarOf, badgeUrls, roleOf, type Role } from '../sampleViewers';
import { sampleColor } from '../sampleChannel';
import { channelPath, get, list, minutesAgo, one, sampleChannelId } from './shape';
import { internalIdOf, twitchIdOf } from './viewers';

// What the sample channel's chat said in the last half hour, oldest first. Friendly lines only.
const lines = [
  {
    login: 'daisy_plays',
    text: 'good evening everyone, the stream looks great tonight',
    ago: 28,
  },
  {
    login: 'mod_kris',
    text: 'welcome in! the bot answers !commands if you need ideas',
    ago: 26,
  },
  {
    login: 'toast_goblin',
    text: 'that last build was so smooth',
    ago: 22,
  },
  {
    login: 'nite_owl22',
    text: 'chat, who else is here for the late session?',
    ago: 19,
  },
  {
    login: 'crumb_tv',
    text: 'thanks for hanging out, today we ship the settings page',
    ago: 17,
  },
  {
    login: 'pixel_moth',
    text: 'the new theme is so cozy',
    ago: 13,
  },
  {
    login: 'late_lurker',
    text: 'first message in a month, hello!',
    ago: 9,
  },
  {
    login: 'daisy_plays',
    text: '!uptime',
    ago: 6,
  },
  {
    login: 'moss_wizard',
    text: 'coffee break time? I will refill mine',
    ago: 3,
  },
  {
    login: 'tiny_comet',
    text: 'hi from a new viewer, glad I found this stream',
    ago: 1,
  },
] as const;

const badgeSetOf = (role: Role) => ({
  setId: role,
  id: '1',
  info: null,
  urls: badgeUrls(role),
}) as const satisfies object;

function lineRow(line: (typeof lines)[number], position: number) {
  const role = roleOf(line.login);

  return {
    id: `sample-line-${position}`,
    channelId: sampleChannelId,
    userId: twitchIdOf(line.login),
    displayName: line.login,
    username: line.login,
    message: line.text,
    fragments: [
      {
        type: 'text',
        text: line.text,
        emote: null,
        cheermote: null,
        mention: null,
        linkUrl: null,
        linkPreview: null,
        gif: null,
      },
    ],
    userType: '',
    isSubscriber: role === 'subscriber',
    isVip: role === 'vip',
    isModerator: role === 'moderator',
    isBroadcaster: role === 'broadcaster',
    isCheer: false,
    isCommand: line.text.startsWith('!'),
    badges: role === undefined
      ? []
      : [badgeSetOf(role)],
    bitsAmount: 0,
    color: sampleColor(line.login),
    messageType: 'text',
    replyToMessageId: null,
    replyParentMessageBody: null,
    replyParentUserName: null,
    timestamp: minutesAgo(line.ago),
    avatarUrl: avatarOf(line.login),
    pronouns: null,
    provider: 'twitch',
    paint: null,
    isArtist: false,
    kind: 'message',
  } as const satisfies object;
}

const userIdPosition = `${channelPath}/chat/users`.split('/').length;

// The lines of one person, found by their internal id in the path.
function linesOfPerson(url: URL): object {
  const id = url.pathname.split('/')[userIdPosition];
  const rows = lines
    .map((line, position) => ({ line, position }))
    .filter(({ line }) => internalIdOf(line.login) === id)
    .map(({ line, position }) => lineRow(line, position));

  return one({ messages: rows, nextCursor: null });
}

const history = lines.map((line, position) => lineRow(line, position));

export const chatConsoleReplies: FakeReply[] = [
  get(`${channelPath}/chat/users/*/messages`, linesOfPerson),
  get(`${channelPath}/chat/messages`, list(history)),
  get(`${channelPath}/chat/sender-options`, one({ canSendAsBot: false })),
  get(`${channelPath}/chat/emotes`, list([])),
  get(`${channelPath}/viewer/me/commands`, list([
    {
      name: 'discord',
      aliases: [],
      arguments: [],
    },
    {
      name: 'socials',
      aliases: [],
      arguments: [],
    },
  ])),
];
