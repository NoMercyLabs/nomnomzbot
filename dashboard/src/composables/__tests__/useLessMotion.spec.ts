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

import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { effectScope, nextTick, type EffectScope } from 'vue';

import { lessMotion } from '@/lib/motion';

import { useReadability, type UseReadability } from '../useReadability';

let scope: EffectScope;

// The device setting "less motion", with the change event a browser sends when the person switches it.
function device(asks: boolean): (next: boolean) => void {
  const query = Object.assign(new EventTarget(), { matches: asks });

  vi.stubGlobal('matchMedia', () => query);

  return (next) => {
    query.matches = next;
    const change = Object.assign(new Event('change'), { matches: next });

    query.dispatchEvent(change);
  };
}

function start(): UseReadability {
  return scope.run(() => useReadability())!;
}

beforeEach(() => {
  localStorage.clear();
  scope = effectScope(true);
});

afterEach(() => {
  scope.stop();
  vi.unstubAllGlobals();
  document.documentElement.removeAttribute('data-rd-motion');
});

it('gives less motion while the device asks for it, and follows a change at once', async () => {
  const setDevice = device(true);

  start();
  expect(lessMotion()).toBe(true);

  setDevice(false);
  await nextTick();
  expect(lessMotion()).toBe(false);
});

it('gives less motion to a person who chose it here on a device that does not ask', async () => {
  device(false);

  const { settings } = start();

  expect(lessMotion()).toBe(false);

  settings.value = { ...settings.value, motion: 'reduce' };
  await nextTick();
  expect(lessMotion()).toBe(true);
});
