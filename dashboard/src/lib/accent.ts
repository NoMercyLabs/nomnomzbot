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

// The accent family comes from one channel color, as in the approved mockups (base/accent.js,
// itself a port of Tokens.withAccent()). Blends happen in gamma sRGB, as Compose Color does.

import { shownTheme, type Theme } from './theme';

export type Rgb = [number, number, number];

// The color the mockups were approved with; it stands in until a channel is chosen.
export const defaultAccent: string = '#FF014F';

// The surfaces of styles/tokens.css as hex.
const schemes = {
  dark: {
    background: '#090909',
    card: '#181818',
    foreground: '#eeeeee',
    muted: '#222222',
    sidebar: '#0f0f0f',
    hint: '#b0b0b0',
    link: '#60a5fa',
  },
  light: {
    background: '#ffffff',
    card: '#ffffff',
    foreground: '#0a0a0a',
    muted: '#f5f5f5',
    sidebar: '#f2f2f2',
    hint: '#636363',
    link: '#1d4ed8',
  },
} as const satisfies Record<
  Theme,
  Record<'background' | 'card' | 'foreground' | 'muted' | 'sidebar' | 'hint' | 'link', string>
>;
const nearWhite: Rgb = [250 / 255, 250 / 255, 250 / 255];
const nearBlack: Rgb = [23 / 255, 23 / 255, 23 / 255];

function parse(hex: string): Rgb | null {
  const digits = hex.trim().replace(/^#/, '');

  if (!/^[0-9a-fA-F]{6}$/.test(digits))
    return null;

  return [0, 2, 4].map((i) => parseInt(digits.slice(i, i + 2), 16) / 255) as Rgb;
}

function rgb(hex: string): Rgb {
  return parse(hex)!;
}

// A channel from 0..1 to a whole number 0..255, clamped so a blend that overshoots stays in range.
function toByte(channel: number): number {
  const clamped = Math.min(1, Math.max(0, channel));

  return Math.round(clamped * 255);
}

function css(color: Rgb): string {
  const bytes = color.map(toByte);

  return `rgb(${bytes.join(' ')})`;
}

export function luminance(color: Rgb): number {
  const linear = (v: number): number =>
    v <= 0.04045
      ? v / 12.92
      : Math.pow((v + 0.055) / 1.055, 2.4);

  return 0.2126 * linear(color[0]) + 0.7152 * linear(color[1]) + 0.0722 * linear(color[2]);
}

export function contrast(a: Rgb, b: Rgb): number {
  const x = luminance(a);
  const y = luminance(b);

  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
}

function blend(a: Rgb, b: Rgb, f: number): Rgb {
  return a.map((v, i) => v + (b[i]! - v) * f) as Rgb;
}

// The least contrast white text on an accent may have; under it the text turns black (WCAG 1.4.11 3:1).
const inkMin = 3;

// Text on the color is white, as the owner asked (2026-10-14); black only where white falls under inkMin.
function ink(color: Rgb): Rgb {
  return contrast(color, nearWhite) >= inkMin
    ? nearWhite
    : nearBlack;
}

// Moves the color toward `toward` until it reads at `min` on the background and with its own ink.
function readableOn(color: Rgb, background: Rgb, toward: Rgb, min: number): Rgb {
  let c: Rgb = color;

  for (let i = 0; i < 20; i++) {
    if (contrast(c, background) >= min && contrast(c, ink(c)) >= inkMin)
      return c;

    c = blend(c, toward, 0.08);
  }

  return c;
}

function readableWith(color: Rgb, other: Rgb, toward: Rgb, min: number): Rgb {
  let c: Rgb = color;

  for (let i = 0; i < 30; i++) {
    if (contrast(c, other) >= min)
      return c;

    c = blend(c, toward, 0.08);
  }

  return c;
}

// A selected row carries hint text and links; the tint gives way until both still read at 4.5:1.
function tint(base: Rgb, accent: Rgb, start: number, theme: Theme): Rgb {
  let f: number = start;
  let c: Rgb = blend(base, accent, f);

  while (
    f > 0.02 &&
    (contrast(c, rgb(schemes[theme].hint)) < 4.5 || contrast(c, rgb(schemes[theme].link)) < 4.5)
  ) {
    f -= 0.02;
    c = blend(base, accent, f);
  }

  return c;
}

export function accentTokens(hex: string, theme: Theme): Record<string, string> {
  const raw = parse(hex);

  if (!raw)
    return {};

  const scheme = schemes[theme];
  const background = rgb(scheme.background);
  const foreground = rgb(scheme.foreground);
  // Links stand on cards; the page lies further from the text color, so what reads on a card reads there too.
  const accent = readableOn(raw, rgb(scheme.card), foreground, 4.5);
  const mutedTint = tint(rgb(scheme.muted), accent, 0.2, theme);
  const sidebarTint = tint(rgb(scheme.sidebar), accent, 0.18, theme);

  return {
    primary: css(accent),
    'primary-foreground': css(ink(accent)),
    secondary: css(blend(background, accent, 0.32)),
    'secondary-foreground': css(foreground),
    accent: css(mutedTint),
    'accent-foreground': css(foreground),
    'sidebar-primary': css(readableWith(raw, nearWhite, nearBlack, 4.5)),
    'sidebar-primary-foreground': css(nearWhite),
    'sidebar-accent': css(sidebarTint),
    'sidebar-accent-foreground': css(foreground),
  };
}

let paintedAccent = defaultAccent;

export function applyAccent(hex: string): void {
  const tokens = Object.entries(accentTokens(hex, shownTheme.value));

  if (tokens.length === 0)
    return;

  paintedAccent = hex;

  for (const [name, value] of tokens) {
    document.documentElement.style.setProperty(`--${name}`, value);
  }
}

// The same accent again, mixed for the theme the page shows now.
export function repaintAccent(): void {
  applyAccent(paintedAccent);
}

// Someone else's chat color, lifted toward the text color until it reads at `min` on every surface a name stands
// on. The raised row (muted) is the hardest one in the dark theme, the sidebar in the light one.
// A color that cannot be read as hex comes back as null, so the caller keeps its own fallback.
export function readableNameColor(hex: string, theme: Theme, min: number = 4.5): string | null {
  const raw = parse(hex);

  if (!raw)
    return null;

  const scheme = schemes[theme];
  const foreground = rgb(scheme.foreground);
  const onRow = readableOn(raw, rgb(scheme.muted), foreground, min);

  const onSidebar = readableOn(onRow, rgb(scheme.sidebar), foreground, min);

  return css(onSidebar);
}
