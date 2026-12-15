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

// What an OBS source draws on the canvas. A capture never reaches the dashboard, so it shows what it captures:
// a game or the main screen plays the game video, a camera plays the camera video, and a window shows a poster
// of the app it captures. Any other source is a named box.
import type { Widget } from '@/api/widgets';

/** The looping test video a capture shows. */
export type CaptureSample = 'game' | 'camera';

/** The app layout a window poster draws. */
export type AppLayout = 'music' | 'browser' | 'chat' | 'code' | 'window';

export type CanvasLook =
  | { type: 'widget'; widget: Widget } |
  { type: 'video'; sample: CaptureSample } |
  { type: 'app'; app: AppLayout } |
  { type: 'color'; color: string } |
  { type: 'poster'; kind: 'browser' | 'other' };

// OBS input kinds per platform: Windows, macOS and Linux each name their captures differently.
const CAMERA_KINDS = /dshow_input|av_capture|avcapture|v4l2|ffmpeg_source|vlc_source/;
const GAME_KINDS = /game_capture/;
const WINDOW_KINDS = /window_capture|xcomposite/;
const SCREEN_KINDS = /monitor_capture|display_capture|screen_capture|xshm|pipewire/;

// Source names of the apps streamers capture, and the layout each one's poster draws.
const APP_NAMES = [
  [/spotify|music|itunes|tidal|deezer/i, 'music'],
  [/chrome|firefox|brave|edge|safari|opera|vivaldi|browser/i, 'browser'],
  [/discord|claude|chatgpt|slack|teams|telegram|whatsapp|signal/i, 'chat'],
  [/visual studio|vs ?code|rider|intellij|webstorm|sublime|notepad|terminal/i, 'code'],
] as const satisfies readonly (readonly [RegExp, AppLayout])[];

function appOf(name: string): AppLayout | null {
  return APP_NAMES.find(([pattern]) => pattern.test(name))?.[1] ?? null;
}

/**
 * The look of a non-widget source, from its OBS input kind and its name. A color source OBS gave a color for draws
 * that color; the source's size comes from its frame.
 */
export function captureLook(inputKind: string, name: string, color: string | null = null) {
  if (color !== null)
    return { type: 'color', color } as const satisfies CanvasLook;

  if (CAMERA_KINDS.test(inputKind))
    return { type: 'video', sample: 'camera' } as const satisfies CanvasLook;

  if (GAME_KINDS.test(inputKind))
    return { type: 'video', sample: 'game' } as const satisfies CanvasLook;

  if (WINDOW_KINDS.test(inputKind))
    return { type: 'app', app: appOf(name) ?? 'window' } as const satisfies CanvasLook;

  // A screen capture that names an app captures that app (macOS captures one app's windows); else the main screen.
  if (SCREEN_KINDS.test(inputKind)) {
    const app = appOf(name);

    return app === null
      ? { type: 'video', sample: 'game' } as const satisfies CanvasLook
      : { type: 'app', app } as const satisfies CanvasLook;
  }

  // A browser source never loads here: its page may be this bot's own overlay, which would draw itself again.
  return {
    type: 'poster',
    kind: inputKind === 'browser_source'
      ? 'browser'
      : 'other',
  } as const satisfies CanvasLook;
}
