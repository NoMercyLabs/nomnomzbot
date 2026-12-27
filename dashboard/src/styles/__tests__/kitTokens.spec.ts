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

import { buttonVariants } from '@/components/ui/button';
import type { Theme } from '@/lib/accent';
import {
  accentTokens,
  contrast,
  defaultAccent,
  readableNameColor,
} from '@/lib/accent';

import {
  kitColorNames,
  readColor,
  resolvedToken,
  tokenColor,
} from './tokenColors';

const themes: readonly Theme[] = ['dark', 'light'];
const surfaces: readonly string[] = [
  '--background',
  '--card',
  '--muted',
];

// Words and the fill they stand on: 4.5:1.
const words: readonly (readonly [text: string, fill: string])[] = [
  ['--kit-ink', '--kit-pill-from'],
  ['--kit-ink', '--kit-pill-to'],
  ['--kit-ink', '--kit-pill-pressed'],
  ['--kit-ink-soft', '--kit-pill-to'],
  ['--kit-lilac', '--kit-surface'],
  ['--kit-lilac', '--kit-surface-hover'],
  ['--kit-lilac', '--kit-surface-pressed'],
  ['--kit-lilac', '--kit-danger'],
  ['--kit-lilac', '--kit-danger-hover'],
  ['--kit-lilac', '--kit-danger-pressed'],
  ['--kit-quiet-text', '--kit-quiet-bg'],
  ['--kit-quiet-text-hover', '--kit-quiet-bg-hover'],
  ['--kit-quiet-text-hover', '--kit-quiet-bg-pressed'],
  ['--kit-outline-ink', '--background'],
  ['--kit-outline-ink', '--card'],
  ['--kit-outline-ink', '--muted'],
];

// The parts that show where a control is and what state it is in: 3:1 on every surface. A see-through edge has no
// contrast of its own; its carrier shows the control then.
const parts: readonly { part: string; carrier?: string }[] = [
  { part: '--input' },
  { part: '--ring' },
  { part: '--kit-outline' },
  { part: '--kit-checked-edge' },
  { part: '--kit-quiet-edge', carrier: '--kit-quiet-text' },
  { part: '--kit-switch-off-edge' },
  { part: '--kit-switch-on-edge', carrier: '--kit-pill-to' },
  { part: '--kit-thumb-off-from' },
  { part: '--kit-thumb-off-to' },
  { part: '--kit-range-track' },
  { part: '--kit-range-fill' },
];

// Two parts of one slider that touch: 3:1.
const neighbors: readonly (readonly [part: string, other: string])[] = [
  ['--kit-range-fill', '--kit-range-track'],
  ['--kit-range-thumb', '--kit-range-fill'],
];

// The tooltip is known by its fill and words; its edge is only decoration.
const decoration: readonly string[] = ['--kit-tooltip-border'];

describe.each(themes)('the %s kit tokens', (theme) => {
  it.each(words)('%s reads on %s at 4.5:1', (text, fill) => {
    const under = tokenColor(theme, fill);
    const ink = tokenColor(theme, text, under);

    expect(contrast(ink, under)).toBeGreaterThanOrEqual(4.5);
  });

  it.each(parts)('$part shows on the page, a card and a raised row at 3:1', ({ part, carrier }) => {
    const shown = resolvedToken(theme, part) === 'transparent'
      ? carrier ?? part
      : part;

    const faint = surfaces.filter((surface) => {
      const under = tokenColor(theme, surface);
      const edge = tokenColor(theme, shown, under);

      return contrast(edge, under) < 3;
    });

    expect(faint).toEqual([]);
  });

  it.each(neighbors)('%s stands apart from %s at 3:1', (part, other) => {
    const first = tokenColor(theme, part);
    const second = tokenColor(theme, other);

    expect(contrast(first, second)).toBeGreaterThanOrEqual(3);
  });

  it.each(['#0000FF', '#8A2BE2', '#FFFF00'])('a viewer name in %s reads on a card and a raised row at 4.5:1', (sent) => {
    const name = readColor(readableNameColor(sent, theme) ?? '');
    const unreadable = ['--card', '--muted'].filter((surface) =>
      contrast(name, tokenColor(theme, surface)) < 4.5);

    expect(unreadable).toEqual([]);
  });

  it('a link in the default accent reads on a card at 4.5:1', () => {
    const link = readColor(accentTokens(defaultAccent, theme).primary ?? '');

    expect(contrast(link, tokenColor(theme, '--card'))).toBeGreaterThanOrEqual(4.5);
  });

  // Seen without color, the focus line is still clearly lighter or darker than the edge of a wrong field.
  it('the focus line and the error edge differ in brightness', () => {
    const focus = tokenColor(theme, '--ring');
    const error = tokenColor(theme, '--destructive');

    expect(contrast(focus, error)).toBeGreaterThanOrEqual(2);
  });
});

describe('the kit tokens as a set', () => {
  it('has a contrast rule for every kit color, so a new token cannot skip the check', () => {
    const covered = new Set<string>(decoration);

    for (const name of words.flat()) {
      covered.add(name);
    }

    for (const name of neighbors.flat()) {
      covered.add(name);
    }

    for (const { part } of parts) {
      covered.add(part);
    }

    const names = kitColorNames();

    // Without a token found the check proves nothing.
    expect(names.length).toBeGreaterThan(20);
    expect(names.filter((name) => !covered.has(name))).toEqual([]);
  });

  it('lifts a dark card one clear step off the page', () => {
    const page = tokenColor('dark', '--background');
    const card = tokenColor('dark', '--card');

    expect(contrast(page, card)).toBeGreaterThanOrEqual(1.1);
  });

  it('paints the red button from the measured fills, with no shade laid over them', () => {
    const classes = buttonVariants({ variant: 'destructive' }).split(' ');

    expect(classes.filter((name) => /shadow|danger/.test(name))).toEqual([
      'bg-(--kit-danger)',
      'hover:bg-(--kit-danger-hover)',
      'active:bg-(--kit-danger-pressed)',
    ]);
  });
});
