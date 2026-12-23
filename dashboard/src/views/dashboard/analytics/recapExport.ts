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

export type RecapSize = { width: number; height: number };

export type RecapResolution = RecapSize & { assumed: boolean };

// An old recap stored no output resolution; this is the size the page assumes (and labels as assumed).
const FALLBACK = { width: 1920, height: 1080 } as const satisfies RecapSize;

// The IHDR chunk starts at byte 8 of a PNG; its width and height are the 4-byte numbers at bytes 16 and 20.
const IHDR_WIDTH = 16;
const IHDR_HEIGHT = 20;

export function recapResolution(recap: {
  outputWidth?: number | null;
  outputHeight?: number | null;
}): RecapResolution {
  const { outputWidth: width, outputHeight: height } = recap;

  return width && height
    ? {
        width,
        height,
        assumed: false,
      }
    : { ...FALLBACK, assumed: true };
}

// Overlays are drawn for a page whose short side is this many pixels.
const PAGE_SHORT_SIDE = 1080;

// The page a recap of this size is drawn on: the same shape, at the size overlays are made for.
export function recapPage(size: RecapSize) {
  const scale = Math.min(size.width, size.height) / PAGE_SHORT_SIDE;

  return {
    width: Math.round(size.width / scale),
    height: Math.round(size.height / scale),
  } as const satisfies RecapSize;
}

export function pngSize(dataUrl: string) {
  const start = dataUrl.indexOf(',') + 1;
  const header = dataUrl.slice(start, start + 32);
  const binary = atob(header);
  const bytes = Uint8Array.from(binary, (char) =>
    char.charCodeAt(0));
  const view = new DataView(bytes.buffer);
  const width = view.getUint32(IHDR_WIDTH);
  const height = view.getUint32(IHDR_HEIGHT);

  return { width, height } as const satisfies RecapSize;
}
