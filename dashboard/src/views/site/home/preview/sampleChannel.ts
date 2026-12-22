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

import { keysOf, oneOf } from '@/lib/array';

// The invented channel the public home page shows. All of it is sample data for a made-up channel; none of it is
// read from a real channel, and the page says so next to every preview. The records the previews read live in
// preview/replies and use this channel; no preview shows a number from anywhere else.
export const sampleChannel = {
  isSample: true,
  handle: 'crumb_tv',
  viewers: 58,
  uptimeMinutes: 134,
  // How long ago the sample install was set up. A record a fresh install seeds (commands, pipelines, widgets)
  // is dated from this moment, so the lists read as a few weeks old instead of "just now".
  installedMinutesAgo: 60 * 24 * 21,
} as const;

// The Twitch chat color each invented viewer picked, so names look the way they do in a real chat.
const chatColors = {
  crumb_tv: '#FF4F8B',
  daisy_plays: '#FFB000',
  toast_goblin: '#00C2A8',
  nite_owl22: '#8A6CFF',
  pixel_moth: '#5AC8FA',
  late_lurker: '#9ACD32',
  mod_kris: '#FF6A3D',
  moss_wizard: '#2ECC71',
  byte_baker: '#E056FD',
  tiny_comet: '#1E90FF',
  // The moderation ladder's viewers (site.home.areas.moderation.scene.rows).
  viewer_204: '#FF7F50',
  chat_fan99: '#DAA520',
  spam_bot_7: '#B22222',
  best_viewers_bot: '#B22222',
} as const satisfies Record<string, string>;

export function sampleColor(name: string): string | null {
  const viewer = oneOf(keysOf(chatColors), name.toLowerCase());

  return viewer
    ? chatColors[viewer]
    : null;
}
