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
import { channelPath, get, one } from './shape';

const playlists = [
  {
    id: 'sample-playlist-0',
    name: 'Stream chill',
    trackCount: 48,
  },
  {
    id: 'sample-playlist-1',
    name: 'Deep focus coding',
    trackCount: 112,
  },
  {
    id: 'sample-playlist-2',
    name: 'Night owl mix',
    trackCount: 63,
  },
  {
    id: 'sample-playlist-3',
    name: 'Boss fight energy',
    trackCount: 37,
  },
].map((playlist) => ({
  ...playlist,
  uri: `spotify:playlist:${playlist.id}`,
  imageUrl: null,
  provider: 'spotify',
}));

// The same playlists as the pipeline editor's pick list: the uri a step saves, the name a person reads.
const options = {
  sourceAvailable: true,
  items: playlists.map((playlist) => ({
    value: playlist.uri,
    label: playlist.name,
    secondaryText: `${playlist.trackCount} tracks`,
    state: 0,
  })),
  totalCount: playlists.length,
};

export const musicPlaylistReplies: FakeReply[] = [
  get(`${channelPath}/music/playlists`, one(playlists)),
  get('/api/v1/pipelines/options/music_playlist', one(options)),
];
