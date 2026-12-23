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

// On Twitch a sub, a gift, a raid and a cheer arrive twice: as a chat line (a notice, or the cheer message)
// and as a channel event. The chat line says more, so it wins; the channel event line stays only where no
// chat line tells the same thing (Kick, YouTube). The server's history keeps the same rule (ChatEventTwins.cs).
import type { ChatLine } from '@/api/chat';
import { lookup } from '@/lib/array';

// The Twitch notice type and the channel event type that tell the same thing.
const noticeTwins = {
  sub: 'subscription',
  resub: 'resub',
  sub_gift: 'gift',
  community_sub_gift: 'gift',
  raid: 'raid',
} as const satisfies Record<string, string>;

// Both copies of one event arrive within seconds of each other.
const twinWindowMs = 120_000;

function twinType(line: ChatLine): string | null {
  if ((line.kind ?? 'message') === 'message' && Number(line.bitsAmount) > 0)
    return 'cheer';

  if (line.kind !== 'notice')
    return null;

  return lookup(noticeTwins, line.noticeType ?? undefined) ?? null;
}

export function closeInTime(
  first: Pick<ChatLine, 'timestamp'>,
  second: Pick<ChatLine, 'timestamp'>,
): boolean {
  const gap = Math.abs(Date.parse(first.timestamp) - Date.parse(second.timestamp));

  return gap <= twinWindowMs;
}

// Twitch's own stand-in accounts for an anonymous person: ananonymousgifter, ananonymouscheerer.
function isStandIn(line: ChatLine): boolean {
  return line.username.toLowerCase().startsWith('ananonymous');
}

// The server names an anonymous or erased person "Anonymous", with no id.
export function isAnonymous(line: ChatLine): boolean {
  return isStandIn(line) || (line.userId === '' && ['', 'Anonymous'].includes(line.displayName));
}

// The event of an anonymous gifter or cheerer names nobody; its chat line stands on a stand-in account.
function isSamePerson(eventLine: ChatLine, chatLine: ChatLine): boolean {
  return eventLine.userId === chatLine.userId ||
    (eventLine.userId === '' && isStandIn(chatLine));
}

function areTwins(eventLine: ChatLine, chatLine: ChatLine): boolean {
  return eventLine.event !== undefined &&
    isSamePerson(eventLine, chatLine) &&
    eventLine.event.type === twinType(chatLine) &&
    closeInTime(eventLine, chatLine);
}

// True when the feed already holds the chat line that tells this channel event.
export function hasChatTwin(feed: readonly ChatLine[], eventLine: ChatLine): boolean {
  return feed.some((existing) =>
    areTwins(eventLine, existing));
}

// The feed without the channel event line a newly arrived chat line tells again.
export function withoutEventTwin(feed: readonly ChatLine[], chatLine: ChatLine): ChatLine[] {
  return feed.filter((existing) =>
    !areTwins(existing, chatLine));
}
