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

// The area each homepage live widget paints in over a full loop of its scene, measured once by
// scripts/measure-widget-areas.mjs. A fixed area keeps the scale fixed: a widget never zooms or jumps while its
// content grows (Stoney, 2026-12-09, video of the chat box zooming in the OBS window).
import widgetAreas from './widgetAreas.json';

export type Area = {
  x: number;
  y: number;
  width: number;
  height: number;
};

// The overlay size a widget is drawn at, as in OBS.
export const FRAME = { width: 1920, height: 1080 };

export function savedArea(name: string, scene?: string): Area | undefined {
  return (widgetAreas as Record<string, Area | undefined>)[`${name}|${scene ?? ''}`];
}

// The picture that stands in until the live widget runs: the live widget itself, cut to the same area
// (scripts/measure-widget-areas.mjs), so the live one takes its place without a visible change.
export function posterOf(name: string, scene?: string): string {
  const file = scene
    ? `${name}.${scene}`
    : name;

  return `/brand/live/${file}.webp`;
}

// The width a widget takes on the screen it sits on, in percent of that screen: its true share of a 1920 wide
// stream, times `zoom`.
export function widgetWidth(name: string, scene: string | undefined, zoom: number) {
  const area = savedArea(name, scene);

  return area
    ? `${(area.width / FRAME.width) * zoom * 100}%`
    : undefined;
}
