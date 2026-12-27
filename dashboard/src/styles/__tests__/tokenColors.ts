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

// Reads the colors of tokens.css per theme, the way the browser does: a light value wins in the light theme, a
// var() is followed, and a see-through color lies on the surface under it.

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

import type { Rgb } from '@/lib/accent';
import type { Theme } from '@/lib/theme';

const tokens = readFileSync(resolve(__dirname, '../tokens.css'), 'utf8');

function block(selector: string): string {
  const start = tokens.indexOf(`${selector} {`);
  const end = tokens.indexOf('\n}', start);

  return tokens.slice(start, end);
}

const blocks = {
  dark: block(':root'),
  light: block(':root.light'),
} as const satisfies Record<Theme, string>;

function find(theme: Theme, name: string): string | undefined {
  const match = new RegExp(`\\n  ${name}: ([^;]+);`).exec(blocks[theme]);

  return match?.[1]?.trim();
}

// The value as written. The light theme falls back to the dark block, which is :root for both.
export function tokenValue(theme: Theme, name: string): string {
  const value = find(theme, name) ?? find('dark', name);

  if (value === undefined)
    throw new Error(`${name} is not defined in tokens.css`);

  return value;
}

// Every kit token that holds a color; the two font tokens hold none.
export function kitColorNames(): string[] {
  const names = [...blocks.dark.matchAll(/\n  (--kit-[a-z-]+):/g)].map((match) => match[1] ?? '');

  return names.filter((name) => !name.startsWith('--kit-font-'));
}

function gamma(linear: number): number {
  const channel = Math.min(1, Math.max(0, linear));

  return channel <= 0.0031308
    ? channel * 12.92
    : 1.055 * channel ** (1 / 2.4) - 0.055;
}

function fromOklch(lightness: number, chroma: number, hue: number) {
  const angle = (hue * Math.PI) / 180;
  const greenRed = chroma * Math.cos(angle);
  const blueYellow = chroma * Math.sin(angle);
  const long = (lightness + 0.3963377774 * greenRed + 0.2158037573 * blueYellow) ** 3;
  const medium = (lightness - 0.1055613458 * greenRed - 0.0638541728 * blueYellow) ** 3;
  const short = (lightness - 0.0894841775 * greenRed - 1.291485548 * blueYellow) ** 3;

  const color: Rgb = [
    gamma(4.0767416621 * long - 3.3077115913 * medium + 0.2309699292 * short),
    gamma(-1.2684380046 * long + 2.6097574011 * medium - 0.3413193965 * short),
    gamma(-0.0041960863 * long - 0.7034186147 * medium + 1.707614701 * short),
  ];

  return color;
}

interface Paint {
  color: Rgb;
  alpha: number;
}

function readPaint(value: string): Paint {
  const hex = /^#([\da-f]{2})([\da-f]{2})([\da-f]{2})$/i.exec(value);

  if (hex) {
    const [red, green, blue] = hex.slice(1).map((digits) => parseInt(digits, 16) / 255);

    return { color: [red ?? 0, green ?? 0, blue ?? 0], alpha: 1 };
  }

  const parts = /^(oklch|rgb)\(\s*([\d.]+) ([\d.]+) ([\d.]+)(?: \/ ([\d.]+))?\s*\)$/.exec(value);

  if (!parts)
    throw new Error(`${value} is not a color this test can read`);

  const [first = 0, second = 0, third = 0] = parts.slice(2, 5).map(Number);

  return {
    color: parts[1] === 'oklch'
      ? fromOklch(first, second, third)
      : [first / 255, second / 255, third / 255],
    alpha: Number(parts[5] ?? 1),
  };
}

// A written color as it shows on `under`.
export function readColor(value: string, under: Rgb = [0, 0, 0]) {
  const { color, alpha } = readPaint(value);

  const shown: Rgb = [
    under[0] + (color[0] - under[0]) * alpha,
    under[1] + (color[1] - under[1]) * alpha,
    under[2] + (color[2] - under[2]) * alpha,
  ];

  return shown;
}

// The token with every var() followed to the value it ends at.
export function resolvedToken(theme: Theme, name: string): string {
  const value = tokenValue(theme, name);
  const reference = /^var\((--[a-z\d-]+)\)$/.exec(value)?.[1];

  return reference === undefined
    ? value
    : resolvedToken(theme, reference);
}

export function tokenColor(theme: Theme, name: string, under?: Rgb): Rgb {
  const value = resolvedToken(theme, name);

  return readColor(value, under);
}
