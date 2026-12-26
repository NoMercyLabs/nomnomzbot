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
import { renderPlayPauseKey } from "../nowPlaying/keyRenderer.js";

/**
 * Live key: play/pause icon + elapsed time, redrawn every second while visible (streamdeck-plugin.md P4).
 * Manifest declares 2 native States (play/pause) so the key shows the right icon before the plugin
 * connects or if a custom-image redraw ever fails; the live image covers the state's own picture.
 * iconName is unused (this action fully owns its own face) but still required by the abstract base contract.
 */
@action({ UUID: "bot.nomnomzbot.streamdeck.music.music-play-pause" })
export class PlayPauseAction extends MusicAction {
  protected readonly actionType = "music_play_pause";
  protected readonly iconName = "play";
  protected override readonly redrawEveryMs = 1000;

  protected override face(settings: JsonObject): KeyFace {
    return {
      state: nowPlayingState.current?.isPlaying ? 1 : 0,
      image: renderPlayPauseKey(nowPlayingState, backgroundColorOf(settings)),
    };
  }
}
