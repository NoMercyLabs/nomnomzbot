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

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

import { describe, expect, it } from 'vitest';

import { buttonVariants } from '@/components/ui/button';
import { toggleVariants } from '@/components/ui/toggle';

const tokens = readFileSync(resolve(__dirname, '../tokens.css'), 'utf8');

// The outline button is a quiet control. In the light theme it painted the dark kit surface (#222) on every
// page, heavier than the primary beside it (owner screenshots 2026-12-04).
function block(selector: string): string {
  const start = tokens.indexOf(`${selector} {`);
  const end = tokens.indexOf('\n}', start);

  return tokens.slice(start, end);
}

function token(scope: string, name: string): string {
  const match = new RegExp(`${name}: ([^;]+);`).exec(scope);

  if (match?.[1] === undefined)
    throw new Error(`${name} is not defined in this block`);

  return match[1].trim();
}

function channel(hex: string, from: number): number {
  const value = parseInt(hex.slice(from, from + 2), 16) / 255;

  return value <= 0.04045
    ? value / 12.92
    : ((value + 0.055) / 1.055) ** 2.4;
}

function luminance(hex: string): number {
  return 0.2126 * channel(hex, 1) + 0.7152 * channel(hex, 3) + 0.0722 * channel(hex, 5);
}

function contrast(a: string, b: string): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);

  return ((light ?? 0) + 0.05) / ((dark ?? 0) + 0.05);
}

const dark = block(':root');
const light = block(':root.light');
const states = [
  ['rest', '--kit-quiet-bg', '--kit-quiet-text'],
  ['hover', '--kit-quiet-bg-hover', '--kit-quiet-text-hover'],
] as const;

describe('quiet kit tokens', () => {
  it.each(states)('light %s: the words read on the fill at 4.5:1 and the fill is lighter than the words', (_state, bg, text) => {
    const fill = token(light, bg);
    const words = token(light, text);

    expect(luminance(fill)).toBeGreaterThan(luminance(words));
    expect(contrast(fill, words)).toBeGreaterThanOrEqual(4.5);
  });

  it.each(states)('dark %s: the fill is darker than the words and they read at 4.5:1', (_state, bg, text) => {
    const fill = token(dark, bg);
    const words = token(dark, text);

    expect(luminance(fill)).toBeLessThan(luminance(words));
    expect(contrast(fill, words)).toBeGreaterThanOrEqual(4.5);
  });

  it('the light fill is a real edge against the page: it has a control edge', () => {
    expect(token(light, '--kit-quiet-edge')).toBe('var(--input)');
    expect(token(dark, '--kit-quiet-edge')).toBe('transparent');
  });

  it('the light pressed fill stays lighter than the words', () => {
    const pressed = luminance(token(light, '--kit-quiet-bg-pressed'));
    const words = luminance(token(light, '--kit-quiet-text'));

    expect(pressed).toBeGreaterThan(words);
  });

  it('the outline button and the outline toggle paint from the quiet tokens, not the dark surface', () => {
    const button = buttonVariants({ variant: 'outline' });
    const toggle = toggleVariants({ variant: 'outline', size: 'sm' });

    for (const classes of [button, toggle]) {
      expect(classes).toContain('bg-(--kit-quiet-bg)');
      expect(classes).toContain('text-(--kit-quiet-text)');
      expect(classes).toContain('hover:bg-(--kit-quiet-bg-hover)');
      expect(classes).toContain('border-(--kit-quiet-edge)');
      expect(classes).not.toContain('bg-(--kit-surface)');
      expect(classes).not.toContain('hover:text-white');
    }
  });

  it('the warning text reads on white at 4.5:1 in the light theme', () => {
    // 0.52 lightness with 0.15 chroma at hue 65 is 5.7:1 on white; the earlier 0.7 was 2.8:1.
    const match = /--warning: oklch\(([\d.]+) ([\d.]+) ([\d.]+)\)/.exec(light);

    expect(match).not.toBeNull();
    expect(Number(match?.[1])).toBeLessThanOrEqual(0.55);
  });
});
