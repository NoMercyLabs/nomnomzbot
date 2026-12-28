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

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { effectScope, nextTick, type EffectScope } from 'vue';

import { accentTokens, applyAccent } from '@/lib/accent';
import { showTheme } from '@/lib/theme';

import { themeChoice, useTheme } from '../useTheme';

const firstPaintFile = resolve(process.cwd(), 'public/first-paint.js');
const firstPaint = readFileSync(firstPaintFile, 'utf8');
const root = document.documentElement;

let scope: EffectScope;

function setDevice(isLight: boolean): void {
  const query = Object.assign(new EventTarget(), { matches: isLight });

  vi.stubGlobal('matchMedia', () => query);
}

function look() {
  return {
    light: root.classList.contains('light'),
    bar: document.querySelector('meta[name="theme-color"]')?.getAttribute('content'),
  };
}

beforeEach(() => {
  scope = effectScope(true);
  document.head.innerHTML = '<meta name="theme-color" content="#121212" />';
});

afterEach(async () => {
  scope.stop();
  themeChoice.value = 'dark';
  await nextTick();
  showTheme('dark');
  root.removeAttribute('style');
  vi.unstubAllGlobals();
});

describe('the theme of the page', () => {
  it.each([
    ['dark', true, false],
    ['light', false, true],
    ['device', true, true],
    ['device', false, false],
  ] as const)('%s on a device that is light: %s, the same before the first paint and in the app', async (choice, device, light) => {
    setDevice(device);
    themeChoice.value = choice;
    await nextTick();

    // oxlint-disable-next-line no-new-func -- the browser runs this file as a plain script
    new Function(firstPaint)();
    const painted = look();

    showTheme('dark');
    scope.run(useTheme);

    expect(painted.light).toBe(light);
    expect(look()).toEqual(painted);
  });

  it('mixes the channel color again for the new theme', () => {
    setDevice(false);
    scope.run(useTheme);
    applyAccent('#FFFF00');

    themeChoice.value = 'light';

    expect(root.style.getPropertyValue('--primary')).toBe(accentTokens('#FFFF00', 'light').primary);
  });
});
