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

// Who is in chat: the list Twitch gives, plus the people who spoke in the loaded chat and are not on it.
import type { ChatLine } from '@/api/chat';
import type { components } from '@/api/schema';
import { keysOf, merge } from '@/lib/array';

import { isChatMessage } from './chatEvents';

export type ListedPeople = components['schemas']['ChatParticipants'];
export type PersonRole = components['schemas']['ChatParticipantRole'];

export type Person = {
  key: string;
  userId: string;
  provider: string;
  name: string;
  pictureUrl: string | null;
  color: string | null;
  pronouns: string | null;
  role: PersonRole;
};

type GroupRow = {
  kind: 'group';
  key: string;
  role: PersonRole;
  count: number;
  folded: boolean;
  // Someone of another platform is in it, so its title may not name Twitch alone.
  mixed: boolean;
};

type PersonLine = {
  kind: 'person';
  key: string;
  person: Person;
};

export type PeopleRow = GroupRow | PersonLine;

// The groups of the list, highest first: the key order is the order on screen.
const roleOrder = keysOf({
  Streamer: true,
  Bot: true,
  Moderator: true,
  Vip: true,
  Artist: true,
  Subscriber: true,
  Viewer: true,
} as const satisfies Record<PersonRole, true>);

// The bot keeps Twitch's answer this long, so a read can be that much older than it looks.
const ANSWER_AGE_MS = 30_000;

const personKey = (provider: string, userId: string): string =>
  `${provider}:${userId}`;

function spoke(line: ChatLine): boolean {
  if (!isChatMessage(line) || line.sending || line.removed === 'banned')
    return false;

  // A shared chat guest is in their own channel's chat, not in this one.
  return !line.sourceChannelName && Boolean(line.userId) && Boolean(line.displayName?.trim());
}

function roleOfLine(line: ChatLine, isBot: boolean): PersonRole {
  if (line.isBroadcaster)
    return 'Streamer';

  if (isBot)
    return 'Bot';

  if (line.isModerator)
    return 'Moderator';

  if (line.isVip)
    return 'Vip';

  if (line.isArtist)
    return 'Artist';

  return line.isSubscriber
    ? 'Subscriber'
    : 'Viewer';
}

function speakers(lines: readonly ChatLine[]): Person[] {
  const latest = new Map<string, ChatLine>();
  const humans = new Set<string>();

  for (const line of lines.filter(spoke)) {
    const key = personKey(line.provider ?? 'twitch', line.userId);

    latest.set(key, line);

    // An owner's account can hold the bot's replies and their own words; then it is a person.
    if (!line.botReplyKind) {
      humans.add(key);
    }
  }

  return [...latest].map(([key, line]) => ({
    key,
    userId: line.userId,
    provider: line.provider ?? 'twitch',
    name: line.displayName,
    pictureUrl: line.avatarUrl ?? null,
    color: line.color || null,
    pronouns: line.pronouns ?? null,
    role: roleOfLine(line, !humans.has(key)),
  }));
}

// `readAt` is when the list arrived. With a list, a Twitch speaker who is not on it counts only after that:
// whoever spoke before it and is missing has left.
export function peopleInChat(
  listed: ListedPeople | null,
  lines: readonly ChatLine[],
  readAt: number,
): Person[] {
  const onList = (listed?.people ?? []).map((entry) =>
    ({
      key: personKey('twitch', entry.id),
      userId: entry.id,
      provider: 'twitch',
      name: entry.name,
      pictureUrl: entry.pictureUrl ?? null,
      color: entry.color ?? null,
      pronouns: entry.pronouns ?? null,
      role: entry.role,
    }) as const satisfies Person);

  const known = new Set(onList.map((person) =>
    person.key));
  // The server leaves an empty field out, so no problem is a missing field.
  const complete = listed !== null && !listed.problem;
  const since = readAt - ANSWER_AGE_MS;

  const current = complete
    ? lines.filter((line) =>
        line.provider !== 'twitch' || Date.parse(line.timestamp) > since)
    : lines;
  const unlisted = speakers(current).filter((person) =>
    !known.has(person.key));

  return [...merge(onList, unlisted)];
}

// Twitch's own count, plus the people it did not list.
export function peopleTotal(listed: ListedPeople | null, people: readonly Person[]): number {
  return listed
    ? Number(listed.total) + people.length - listed.people.length
    : people.length;
}

// The list as flat rows: a title per group that has someone, then its people by name. A search finds folded
// viewers too.
export function peopleRows(
  people: readonly Person[],
  search: string,
  viewersFolded: boolean,
): PeopleRow[] {
  const wanted = search.trim().toLowerCase();
  const found = people.filter((person) =>
    person.name.toLowerCase().includes(wanted));

  return roleOrder.flatMap((role) => {
    const members = found
      .filter((person) =>
        person.role === role)
      .sort((left, right) =>
        left.name.localeCompare(right.name));

    if (members.length === 0)
      return [];

    const folded = viewersFolded && role === 'Viewer' && wanted === '';
    const title = {
      kind: 'group',
      key: `group:${role}`,
      role,
      count: members.length,
      folded,
      mixed: members.some((person) =>
        person.provider !== 'twitch'),
    } as const satisfies PeopleRow;
    const rows = folded
      ? []
      : members.map((person) =>
          ({
            kind: 'person',
            key: person.key,
            person,
          }) as const satisfies PeopleRow);

    return [title, ...rows];
  });
}
