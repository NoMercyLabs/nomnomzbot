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
import { toggleVariants } from '@/components/ui/toggle';
import type { Theme } from '@/lib/accent';
import { contrast, luminance } from '@/lib/accent';

import { tokenColor, tokenValue } from './tokenColors';

function brightness(theme: Theme, name: string): number {
  const color = tokenColor(theme, name);

  return luminance(color);
}

// The outline button is a quiet control. In the light theme it painted the dark kit surface (#222) on every
// page, heavier than the primary beside it (owner screenshots 2026-12-04). That its words read on every fill is
// proven in kitTokens.spec.ts.
const states = [
  ['rest', '--kit-quiet-bg', '--kit-quiet-text'],
  ['hover', '--kit-quiet-bg-hover', '--kit-quiet-text-hover'],
] as const;

describe('quiet kit tokens', () => {
  it.each(states)('light %s: the fill is lighter than the words', (_state, fill, words) => {
    expect(brightness('light', fill)).toBeGreaterThan(brightness('light', words));
  });

  it.each(states)('dark %s: the fill is darker than the words', (_state, fill, words) => {
    expect(brightness('dark', fill)).toBeLessThan(brightness('dark', words));
  });

  it('the light fill is a real edge against the page: it has a control edge', () => {
    expect(tokenValue('light', '--kit-quiet-edge')).toBe('var(--input)');
    expect(tokenValue('dark', '--kit-quiet-edge')).toBe('transparent');
  });

  it('the light pressed fill stays lighter than the words', () => {
    const pressed = brightness('light', '--kit-quiet-bg-pressed');

    expect(pressed).toBeGreaterThan(brightness('light', '--kit-quiet-text'));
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
    const text = tokenColor('light', '--warning');

    expect(contrast(text, tokenColor('light', '--card'))).toBeGreaterThanOrEqual(4.5);
  });
});
