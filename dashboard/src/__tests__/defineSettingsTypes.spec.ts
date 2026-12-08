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

  it('takes a setting written like a Vue prop, with the type its default and options give', () => {
    const values = overlay.__nnzSettingsValues({ mode: 'gone', delay: '8' });
    const settings = values.define({
      delay: {
        default: 0,
        label: 'Delay',
        min: 0,
        max: 60,
        step: 1,
      },
      loud: { default: true, showWhen: { mode: 'dark' } },
      accent: { default: '#ff0066', type: 'color' },
      mode: { default: 'dark', options: { dark: 'Dark', light: 'Light' } },
      style: { default: 'wave', options: ['wave', 'rain'] },
      events: { default: ['sub'], options: ['sub', 'raid'] },
      words: { default: [] },
      reward: { default: '', pick: 'reward' },
      timings: { default: { fadeIn: 500 }, label: 'Timing' },
    });

    expectTypeOf(settings.delay).toEqualTypeOf<number>();
    expectTypeOf(settings.loud).toEqualTypeOf<boolean>();
    expectTypeOf(settings.accent).toEqualTypeOf<string>();
    expectTypeOf(settings.mode).toEqualTypeOf<'dark' | 'light'>();
    expectTypeOf(settings.style).toEqualTypeOf<'wave' | 'rain'>();
    expectTypeOf(settings.events).toEqualTypeOf<('sub' | 'raid')[]>();
    expectTypeOf(settings.words).toEqualTypeOf<string[]>();
    expectTypeOf(settings.reward).toEqualTypeOf<string>();
    expectTypeOf(settings.timings.fadeIn).toEqualTypeOf<number>();

    // A saved choice that no longer exists falls back, and a saved "8" is the number 8.
    expect(settings).toEqual({
      delay: 8,
      loud: true,
      accent: '#ff0066',
      mode: 'dark',
      style: 'wave',
      events: ['sub'],
      words: [],
      reward: '',
      timings: { fadeIn: 500 },
    });
  });

  it('reads null for a number that is empty, and the number once it is filled in', () => {
    const values = overlay.__nnzSettingsValues({
      top: '',
      left: 16,
      right: '8',
    });
    const settings = values.define({
      top: {
        default: null,
        type: 'number',
        min: 0,
      },
      left: { default: null, type: 'number' },
      right: field.number(null, { min: 0 }),
    });

    expectTypeOf(settings.top).toEqualTypeOf<number | null>();
    expectTypeOf(settings.right).toEqualTypeOf<number | null>();

    expect(settings).toEqual({
      top: null,
      left: 16,
      right: 8,
    });
  });

  it('refuses a misspelled option and a default that is not one of the options', () => {
    const { define } = overlay.__nnzSettingsValues({});

    // @ts-expect-error mim is not an option (the name is min)
    expect(define({ delay: { default: 0, mim: 1 } })).toEqual({ delay: 0 });

    // @ts-expect-error snow is not one of the options
    define({ style: { default: 'snow', options: ['wave', 'rain'] } });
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
