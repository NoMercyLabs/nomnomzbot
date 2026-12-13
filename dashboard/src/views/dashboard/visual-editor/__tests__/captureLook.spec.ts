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

import { captureLook } from '../components/captureLook';

describe('captureLook', () => {
  it('plays the game video for a game capture, whatever its name', () => {
    expect(captureLook('game_capture', 'Satisfactory')).toEqual({ type: 'video', sample: 'game' });
    expect(captureLook('game_capture', 'Visual Studio')).toEqual({ type: 'video', sample: 'game' });
  });

  it('plays the game video for a capture of the main screen', () => {
    expect(captureLook('monitor_capture', 'Beeldschermopname')).toEqual({ type: 'video', sample: 'game' });
    expect(captureLook('screen_capture', '[C] MacBook')).toEqual({ type: 'video', sample: 'game' });
  });

  it('plays the camera video for every camera kind', () => {
    for (const kind of ['dshow_input', 'av_capture_input', 'macos-avcapture-fast', 'v4l2_input']) {
      expect(captureLook(kind, 'Cam')).toEqual({ type: 'video', sample: 'camera' });
    }
  });

  it('draws an app poster for a window capture, laid out like the app', () => {
    expect(captureLook('window_capture', 'Spotify')).toEqual({ type: 'app', app: 'music' });
    expect(captureLook('window_capture', 'Chrome')).toEqual({ type: 'app', app: 'browser' });
    expect(captureLook('window_capture', 'Firefox')).toEqual({ type: 'app', app: 'browser' });
    expect(captureLook('window_capture', 'Brave')).toEqual({ type: 'app', app: 'browser' });
    expect(captureLook('window_capture', 'Claude')).toEqual({ type: 'app', app: 'chat' });
    expect(captureLook('window_capture', 'Discord')).toEqual({ type: 'app', app: 'chat' });
    expect(captureLook('window_capture', 'Visual Studio 2')).toEqual({ type: 'app', app: 'code' });
    expect(captureLook('window_capture', 'OBS')).toEqual({ type: 'app', app: 'window' });
    expect(captureLook('window_capture', 'Window Capture 3')).toEqual({ type: 'app', app: 'window' });
  });

  it('draws an app poster for a screen capture that names an app', () => {
    expect(captureLook('screen_capture', 'Music')).toEqual({ type: 'app', app: 'music' });
  });

  it('never plays the game video for a window capture', () => {
    expect(captureLook('window_capture', 'Game')).not.toEqual({ type: 'video', sample: 'game' });
  });

  it('names a browser source and any other source as a box', () => {
    expect(captureLook('browser_source', 'Alerts')).toEqual({ type: 'poster', kind: 'browser' });
    expect(captureLook('text_gdiplus', 'BRB')).toEqual({ type: 'poster', kind: 'other' });
  });
});
