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

// The sentences the Music Player widget (music_player.vue) reports as its fault, each with the words the Music
// page shows for it. The widget test fails when the two drift apart.
const PROBLEM_KEYS = new Map<string, string>([
  [
    'Spotify refused the Music Player. Reconnect Spotify, check that the account is Premium, then refresh this source.',
    'dashboard.music.playerProblem.blocked',
  ],
  [
    'OBS blocks the sound of the Music Player. Turn on "Control audio via OBS", then refresh this source.',
    'dashboard.music.playerProblem.muted',
  ],
  [
    'The Music Player could not start Spotify. Check Spotify Premium, then refresh this source.',
    'dashboard.music.playerProblem.error',
  ],
]);

/** A fault the page has no words for still shows, as a problem to fix by refreshing the source. */
export function musicPlayerProblemKey(reported: string): string {
  return PROBLEM_KEYS.get(reported) ?? 'dashboard.music.playerProblem.other';
}
