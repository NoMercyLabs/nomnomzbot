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

import { action } from "@elgato/streamdeck";
import type { JsonObject } from "@elgato/utils";
import type { KeyFace } from "@nomnomzbot/streamdeck-shared";
import { MusicAction, backgroundColorOf } from "./musicAction.js";
import { nowPlayingState } from "../nowPlaying/state.js";
import { renderNowPlayingKey } from "../nowPlaying/keyRenderer.js";
import { getCoverArtDataUri } from "../nowPlaying/coverArt.js";

/** Faster than the plain Play/Pause key's 1s tick — the marquee needs enough steps per second to read
 * as scrolling motion rather than a series of jumps. */
const TICK_MS = 500;

/**
 * Live key: real cover art (fetched once per album-art URL, cached — see coverArt.ts) with a bottom
 * gradient and a scrolling title/artist marquee; a tap toggles playback exactly like Play/Pause.
 */
@action({ UUID: "bot.nomnomzbot.streamdeck.music.music-now-playing" })
export class NowPlayingAction extends MusicAction {
  protected readonly actionType = "music_play_pause";
  protected readonly iconName = "play-pause";
  protected override readonly redrawEveryMs = TICK_MS;

  protected override async face(settings: JsonObject): Promise<KeyFace> {
    const coverArtDataUri = await getCoverArtDataUri(nowPlayingState.current?.albumArtUrl ?? null);
    const tick = Math.floor(Date.now() / TICK_MS);
    return { image: renderNowPlayingKey(nowPlayingState, coverArtDataUri, tick, backgroundColorOf(settings)) };
  }
}
