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
import { MusicAction } from "./musicAction.js";
import { nowPlayingState } from "../nowPlaying/state.js";

interface VolumeMuteSettings extends JsonObject {
  unmuteVolume?: number;
}

/** Live key: volume/volume-mute icon actually flips on the real muted state (volumePercent <= 0),
 * same pattern as Toggle Shuffle/Favorite Toggle — not just a static "mute" glyph with a text label
 * layered on top. The title still shows the live percentage as supplementary detail. */
@action({ UUID: "bot.nomnomzbot.streamdeck.music.music-volume-mute" })
export class VolumeMuteAction extends MusicAction<VolumeMuteSettings> {
  protected readonly actionType = "music_volume_mute";
  protected readonly iconName = "volume";

  protected override resolveParams(settings: VolumeMuteSettings): Record<string, unknown> {
    return { unmuteVolume: settings.unmuteVolume ?? 50 };
  }

  protected override getIconName(_settings: VolumeMuteSettings): string {
    return isMuted(nowPlayingState.current?.volumePercent) ? "volume-mute" : "volume";
  }

  protected override async face(settings: VolumeMuteSettings): Promise<KeyFace> {
    const icon = await super.face(settings);
    return { ...icon, title: volumeTitle(nowPlayingState.current?.volumePercent) };
  }
}

function isMuted(volumePercent: number | undefined): boolean {
  return volumePercent !== undefined && volumePercent <= 0;
}

function volumeTitle(volumePercent: number | undefined): string {
  if (volumePercent === undefined) return "";
  return volumePercent <= 0 ? "Muted" : `${volumePercent}%`;
}
