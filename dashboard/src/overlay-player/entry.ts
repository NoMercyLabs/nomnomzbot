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

import nmplayer from '@nomercy-entertainment/nomercy-video-player';
import { TwitchPlugin } from '@nomercy-entertainment/nomercy-video-player/plugins/twitch';

import { type ClipHandlers, type ClipPlayerLibrary, createClipController } from './clipController';

// The media-share and shoutout-clip overlay widgets play Twitch clips through the published NoMercy video player.
// This file is the entry of one browser script (vite.overlay-player.config.ts builds it to
// /vendor/nomercy-player.js), so the widgets load the player from the bot's own origin and no third-party CDN is
// involved at runtime. The widgets share one clip controller (clipController.ts) through this script.
const library = { nmplayer, TwitchPlugin } as const satisfies ClipPlayerLibrary;

Object.assign(window, {
  NomNomzPlayer: {
    createClipController: (containerId: string, handlers: ClipHandlers) =>
      createClipController(library, containerId, handlers),
  },
});
