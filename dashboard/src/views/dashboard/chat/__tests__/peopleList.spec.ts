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

import { describe, expect, it } from 'vitest';

import type { ChatLine } from '@/api/chat';

import {
  peopleInChat,
  peopleRows,
  peopleTotal,
  type ListedPeople,
  type PeopleRow,
  type Person,
} from '../peopleList';

const READ_AT = Date.parse('2026-12-24T12:00:00Z');
const BEFORE_READ = '2026-12-24T11:00:00Z';
const AFTER_READ = '2026-12-24T12:00:05Z';

const line = (userId: string, name: string, over: object = {}): ChatLine =>
  ({
    id: `${userId}-line`,
    userId,
    displayName: name,
    message: 'hello',
    isSubscriber: false,
    isVip: false,
    isModerator: false,
    isBroadcaster: false,
    isArtist: false,
    isCheer: false,
    messageType: 'text',
    provider: 'twitch',
    color: '#ff69b4',
    timestamp: AFTER_READ,
    ...over,
  }) as unknown as ChatLine;

// The server leaves an empty field out, so a list without a problem has no `problem` at all.
const listed = (over: object = {}): ListedPeople =>
  ({
    people: [
      {
        id: '10',
        login: 'mira',
        name: 'Mira',
        role: 'Moderator',
      },
    ],
    total: 1,
    platformsWithoutList: [],
    ...over,
  }) as Omit<ListedPeople, 'problem'> as ListedPeople;

const named = (people: readonly Person[]): string[] =>
  people.map((person) =>
    `${person.name}:${person.role}`);

const shape = (rows: readonly PeopleRow[]): string[] =>
  rows.map((row) =>
    row.kind === 'group'
      ? `# ${row.role} ${row.count}`
      : row.person.name);

const person = (name: string, role: Person['role']): Person => ({
  key: `twitch:${name}`,
  userId: name,
  provider: 'twitch',
  name,
  pictureUrl: null,
  color: null,
  pronouns: null,
  role,
});

describe('peopleInChat', () => {
  it('keeps the listed role and gives a YouTube speaker the role of their line', () => {
    const speaker = {
      provider: 'youtube',
      isModerator: true,
      timestamp: BEFORE_READ,
    };
    const lines = [line('yt-1', 'Juno', speaker)];

    const people = peopleInChat(listed(), lines, READ_AT);

    expect(named(people)).toEqual(['Mira:Moderator', 'Juno:Moderator']);
  });

  it('adds a Twitch speaker who spoke after the read, not one who spoke long before it', () => {
    const lines = [
      line('11', 'Gone', { timestamp: BEFORE_READ }),
      line('12', 'Fresh', { isSubscriber: true }),
    ];

    const people = peopleInChat(listed(), lines, READ_AT);

    expect(named(people)).toEqual(['Mira:Moderator', 'Fresh:Subscriber']);
  });

  it('lists every speaker when Twitch gave no list', () => {
    const lines = [line('11', 'Early', { isVip: true, timestamp: BEFORE_READ })];
    const nobody = {
      people: [],
      total: 0,
      problem: 'MissingScope',
    };

    const people = peopleInChat(listed(nobody), lines, READ_AT);

    expect(named(people)).toEqual(['Early:Vip']);
  });

  it('lists a listed person who speaks once', () => {
    const lines = [line('10', 'Mira')];

    const people = peopleInChat(listed(), lines, READ_AT);

    expect(named(people)).toEqual(['Mira:Moderator']);
  });

  it('leaves out banned people, shared chat guests and lines that are still being sent', () => {
    const lines = [
      line('11', 'Banned', { removed: 'banned' }),
      line('12', 'Guest', { sourceChannelName: 'elsewhere' }),
      line('13', 'Sending', { sending: { state: 'pending' } }),
      line('', ''),
    ];

    expect(named(peopleInChat(null, lines, READ_AT))).toEqual([]);
  });

  it('calls a speaker a bot only when every line of theirs is a bot reply', () => {
    const lines = [
      line('20', 'Helper', { botReplyKind: 'command' }),
      line('21', 'Owner', { botReplyKind: 'command', isBroadcaster: true }),
      line('21', 'Owner', { isBroadcaster: true }),
    ];

    expect(named(peopleInChat(null, lines, READ_AT))).toEqual(['Helper:Bot', 'Owner:Streamer']);
  });

  it('counts the total Twitch gives plus the people it did not list', () => {
    const answer = listed({ total: 40 });
    const lines = [line('yt-1', 'Juno', { provider: 'youtube' })];

    expect(peopleTotal(answer, peopleInChat(answer, lines, READ_AT))).toBe(41);
  });
});

describe('peopleRows', () => {
  const people = [
    person('zoe', 'Viewer'),
    person('Abe', 'Viewer'),
    person('Kit', 'Moderator'),
    person('Sam', 'Streamer'),
    person('Robo', 'Bot'),
  ];

  it('groups in role order, sorts names inside a group and leaves empty groups out', () => {
    expect(shape(peopleRows(people, '', false))).toEqual([
      '# Streamer 1',
      'Sam',
      '# Bot 1',
      'Robo',
      '# Moderator 1',
      'Kit',
      '# Viewer 2',
      'Abe',
      'zoe',
    ]);
  });

  it('marks a group that also holds someone from another platform', () => {
    const member = { ...person('Juno', 'Subscriber'), provider: 'youtube' };

    const rows = peopleRows([...people, person('Ann', 'Subscriber'), member], '', false);
    const mixed = rows.flatMap((row) =>
      row.kind === 'group' && row.mixed
        ? [row.role]
        : []);

    expect(mixed).toEqual(['Subscriber']);
  });

  it('keeps the title and count of folded viewers', () => {
    expect(shape(peopleRows(people, '', true)).slice(-2)).toEqual(['Kit', '# Viewer 2']);
  });

  it('searches names without regard to case, also among folded viewers', () => {
    expect(shape(peopleRows(people, 'AB', true))).toEqual(['# Viewer 1', 'Abe']);
  });
});
