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

// A person is a platform and the id there: Twitch and Kick can both give out the number 55.
export type PersonRef = {
  platform: string;
  id: string;
};

// A person as a picker shows them: the name, the sign-in name under it and the picture.
export type PersonChoice = PersonRef & {
  label: string;
  subLabel: string;
  imageUrl?: string | null;
};

// The bot leaves the platform out where it means Twitch.
export function personOn(platform: string | null | undefined, id: string) {
  return { platform: platform ?? 'twitch', id } as const satisfies PersonRef;
}

export function isSamePerson(left: PersonRef, right: PersonRef): boolean {
  return left.platform === right.platform && left.id === right.id;
}

// "kick:55": one text for a row key, a query key and the ?u= of a link.
export function personKey(person: PersonRef): string;
export function personKey(person: PersonRef | null): string | null;

export function personKey(person: PersonRef | null): string | null {
  return person && `${person.platform}:${person.id}`;
}

// Null for a text without a colon: an old ?u= holds a login, and a login never has one.
export function parsePersonKey(text: string): PersonRef | null {
  const colon = text.indexOf(':');

  return colon === -1
    ? null
    : { platform: text.slice(0, colon), id: text.slice(colon + 1) };
}

export function personLink(person: PersonRef, tab?: string) {
  return { name: 'dashboard-people', query: { u: personKey(person), tab } };
}
