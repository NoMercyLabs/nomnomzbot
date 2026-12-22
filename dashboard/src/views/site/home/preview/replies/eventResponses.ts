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
import eventResponsesFixture from '../fixtures/event-responses.json';
import { channelPath, fixture, get, minutesAgo, one } from './shape';

export const followEventType = 'channel.follow';

// The thank-yous this channel wrote itself. Every other event keeps the bot's own default line.
const ownMessages = new Map<string, string>([
  [followEventType, 'Welcome to the crumb family, {user}! Grab a seat and a snack.'],
  ['channel.subscribe', 'Thank you for the {tier} sub, {user}! The cookie jar is yours.'],
  ['channel.raid', '{user} is raiding with {viewers} friends! Welcome, everyone, pull up a chair.'],
  ['channel.cheer', '{user} cheered {bits} bits! Chat, say thank you!'],
]);

// What each event can fill into a line, as the bot lists them.
const presets = [
  {
    eventType: followEventType,
    text: 'Welcome {user}! Thanks for the follow!',
    variables: ['user', 'user.id', 'user.name', 'user.provider', 'followed_at'],
  },
  {
    eventType: 'channel.subscribe',
    text: '{user} just subscribed with a {tier} sub!',
    variables: ['user', 'user.id', 'user.provider', 'tier'],
  },
  {
    eventType: 'channel.raid',
    text: '{user} is raiding with {viewers} viewers!',
    variables: ['user', 'user.id', 'user.name', 'viewers'],
  },
  {
    eventType: 'channel.cheer',
    text: '{user} cheered {bits} bits!',
    variables: ['user', 'user.id', 'user.provider', 'bits', 'message', 'also_said', 'anonymous'],
  },
].map((preset) => ({
  eventType: preset.eventType,
  defaultTemplate: {
    key: `eventResponses.default.${preset.eventType.replaceAll('.', '_')}`,
    text: preset.text,
  },
  variables: preset.variables,
}));

const listed = fixture(eventResponsesFixture);

const rows = listed.data.map((row) => ({
  ...row,
  followsPlatformDefault: !ownMessages.has(row.eventType),
}));

function detailOf(eventType: string) {
  const row = rows.find((candidate) => candidate.eventType === eventType);

  return {
    id: row?.id ?? eventType,
    eventType,
    isEnabled: row?.isEnabled ?? true,
    responseType: 'chat_message',
    message: ownMessages.get(eventType) ?? null,
    metadata: {},
    createdAt: minutesAgo(20 * 60 * 24),
    updatedAt: minutesAgo(3 * 60 * 24),
    followsPlatformDefault: row?.followsPlatformDefault ?? true,
    speakWithTts: false,
    toneLines: [],
    target: null,
  } as const satisfies object;
}

function eventTypeOf(url: URL): string {
  const last = url.pathname.split('/').at(-1) ?? '';

  return decodeURIComponent(last);
}

function detailAnswer(url: URL): object {
  const detail = detailOf(eventTypeOf(url));

  return one(detail);
}

export const eventResponseReplies: FakeReply[] = [
  get(`${channelPath}/event-responses`, { ...listed, data: rows }),
  get(`${channelPath}/event-responses/catalog`, one(presets)),
  get(`${channelPath}/event-responses/*`, detailAnswer),
];
