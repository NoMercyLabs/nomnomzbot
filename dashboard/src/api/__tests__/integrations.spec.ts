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

import { connectScopeSets, reconnectScopeSet } from '../integrations';

const spotifySets = [
  'spotify.playback',
  'spotify.library',
  'spotify.streaming',
];

describe('connectScopeSets', () => {
  // !banger and the playlist pickers write to Spotify playlists: a connect without them fails every !banger.
  // The Music Player in OBS needs the streaming permission to play Spotify at all.
  it('asks Spotify for playback, the playlists and streaming in one consent', () => {
    expect(connectScopeSets.spotify.split('+')).toEqual(spotifySets);
  });

  it('asks for each Spotify permission once when a connected channel reconnects', () => {
    expect(reconnectScopeSet('spotify')?.split('+')).toEqual(spotifySets);
  });
});
