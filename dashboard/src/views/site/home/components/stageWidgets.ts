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

// The bot overlays the homepage's OBS window can hold, each with its place on the canvas. `zoom` 1 is the widget's
// true size on a 1920 wide stream; the chat is scaled down to fit beside the game capture, as a streamer resizes it.
export type StageWidget = {
  name: string;
  zoom: number;
  place: string;
};

export const stageWidgets: StageWidget[] = [
  {
    name: 'chat_box',
    zoom: 0.8,
    place: 'right-[1.5%] top-[3%]',
  },
  {
    name: 'alerts',
    zoom: 1,
    place: 'left-[14%] top-[18%]',
  },
  {
    name: 'now_playing',
    zoom: 1,
    place: 'bottom-[3%] left-[2%]',
  },
  {
    name: 'goal_bar',
    zoom: 1,
    place: 'bottom-[3%] right-[1.5%]',
  },
];
