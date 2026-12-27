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

// Whether a viewer can read overlay text over the stream behind it (capture-widgets.mjs --contrast).

// WCAG's minimum for large text; overlay type is large on a 1080-high canvas.
const LOWEST_CONTRAST = 3;
// The part of a line's solid pixels that may fall under it before the line counts as unreadable.
export const MOST_UNREADABLE = 0.1;
// A busy game picture: small squares of light, dark and two saturated colors.
const BUSY = [
  [255, 255, 255],
  [8, 8, 8],
  [232, 197, 71],
  [42, 157, 143],
];
const TILE = 16;

export const BACKDROPS = {
  light: () => BUSY[0],
  busy: (x, y) => BUSY[(Math.floor(x / TILE) + Math.floor(y / TILE)) % BUSY.length],
};

function luminance(color) {
  const [red, green, blue] = color.map((channel) => {
    const share = channel / 255;

    return share <= 0.04045
      ? share / 12.92
      : ((share + 0.055) / 1.055) ** 2.4;
  });

  return (0.2126 * red) + (0.7152 * green) + (0.0722 * blue);
}

function contrastOf(one, other) {
  const first = luminance(one);
  const second = luminance(other);

  return (Math.max(first, second) + 0.05) / (Math.min(first, second) + 0.05);
}

// One pixel of a transparent screenshot as it looks over the backdrop color.
function over(pixels, at, backdrop) {
  const alpha = pixels[at + 3] / 255;

  return backdrop.map((channel, index) => (pixels[at + index] * alpha) + (channel * (1 - alpha)));
}

// How much of the pixel is glyph: the difference between the text filled white and filled black.
function coverageAt(shots, at) {
  const white = shots.white[at + 1] * shots.white[at + 3];
  const black = shots.black[at + 1] * shots.black[at + 3];

  return (white - black) / (255 * 255);
}

/**
 * The share of a text's solid pixels that do not stand out from what is behind them. The four shots are raw RGBA
 * of the same frame: as shown, with the text fill hidden, filled black and filled white. Null when the box holds
 * no fillable glyph (an emoji, a hidden row).
 */
export function unreadableShare(shots, width, box, backdrop) {
  const solid = [];
  let strongest = 0;

  for (let y = box.top; y < box.bottom; y += 1) {
    for (let x = box.left; x < box.right; x += 1) {
      const at = ((y * width) + x) * 4;
      const coverage = coverageAt(shots, at);

      strongest = Math.max(strongest, coverage);
      solid.push({
        x,
        y,
        at,
        coverage,
      });
    }
  }

  if (strongest < 0.2) return null;

  const core = solid.filter((pixel) => pixel.coverage >= strongest * 0.9);
  const unreadable = core.filter((pixel) => {
    const color = backdrop(pixel.x, pixel.y);
    const text = over(shots.shown, pixel.at, color);
    const behind = over(shots.hidden, pixel.at, color);

    return contrastOf(text, behind) < LOWEST_CONTRAST;
  });

  return unreadable.length / core.length;
}
