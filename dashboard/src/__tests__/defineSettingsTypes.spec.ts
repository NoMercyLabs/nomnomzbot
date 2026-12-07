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

import { afterEach, beforeEach, describe, expect, expectTypeOf, it } from 'vitest';
import * as Vue from 'vue';

import '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/settings-values.js';

type SettingsValues = {
  define: NnzOverlaySdk['defineSettings'];
  apply: (next: Record<string, NnzJsonValue>) => void;
};

type OverlayWindow = {
  Vue?: typeof Vue;
  __nnzSettingsValues: (saved: Record<string, NnzJsonValue>) => SettingsValues;
};

const overlay = window as object as OverlayWindow;

// NomNomz.defineSettings({...}) is both the form and the values: this runs the script the overlay runs, and a
// misspelled name or a wrong value type fails vue-tsc, not the stream.
describe('NomNomz.defineSettings', () => {
  beforeEach(() => {
    overlay.Vue = Vue;
  });

  afterEach(() => {
    delete overlay.Vue;
  });

  it('gives each setting its start value and the type of that value', () => {
    const settings = overlay.__nnzSettingsValues({}).define({
      fontSize: 24,
      title: 'Hi',
      loud: false,
      tags: [],
      timings: { fadeIn: 500 },
      accent: field.color('#ff0066'),
      speed: field.number(5, { min: 1, max: 10 }),
      mode: field.select('dark', { dark: 'Dark', light: 'Light' }),
      reward: field.pick('reward', { label: 'Reward' }),
    });

    expectTypeOf(settings.fontSize).toEqualTypeOf<number>();
    expectTypeOf(settings.title).toEqualTypeOf<string>();
    expectTypeOf(settings.loud).toEqualTypeOf<boolean>();
    expectTypeOf(settings.tags).toEqualTypeOf<string[]>();
    expectTypeOf(settings.timings.fadeIn).toEqualTypeOf<number>();
    expectTypeOf(settings.accent).toEqualTypeOf<string>();
    expectTypeOf(settings.speed).toEqualTypeOf<number>();
    expectTypeOf(settings.mode).toEqualTypeOf<'dark' | 'light'>();
    expectTypeOf(settings.reward).toEqualTypeOf<string>();

    expect(settings).toEqual({
      fontSize: 24,
      title: 'Hi',
      loud: false,
      tags: [],
      timings: { fadeIn: 500 },
      accent: '#ff0066',
      speed: 5,
      mode: 'dark',
      reward: '',
    });
  });

  it('keeps what the streamer saved, also when that is off, zero or empty', () => {
    const saved = {
      loud: false,
      speed: 0,
      title: '',
    };
    const settings = overlay.__nnzSettingsValues(saved).define({
      loud: true,
      speed: field.number(5),
      title: 'Hi',
    });

    expect(settings).toEqual({
      loud: false,
      speed: 0,
      title: '',
    });
  });

  it('updates a computed value when the dashboard changes a setting, without a moment where it is missing', () => {
    const values = overlay.__nnzSettingsValues({ speed: 2 });
    const settings = values.define({ speed: field.number(5) });
    const seen: number[] = [];
    const stop = Vue.watchEffect(() => seen.push(settings.speed), { flush: 'sync' });

    values.apply({ speed: 8 });
    values.apply({});
    stop();

    expect(seen).toEqual([2, 8, 5]);
  });

  it('refuses a setting the form does not declare', () => {
    const settings = overlay.__nnzSettingsValues({}).define({ fontSize: 24 });

    // @ts-expect-error fontsize is not declared (the name is fontSize)
    expect(settings.fontsize).toBeUndefined();
  });
});
