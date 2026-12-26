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

// The bot leaves the platform out where it means Twitch.
export function personOn(platform: string | null | undefined, id: string) {
  return { platform: platform ?? 'twitch', id } as const satisfies PersonRef;
}

export function isSamePerson(left: PersonRef, right: PersonRef): boolean {
  return left.platform === right.platform && left.id === right.id;
}
