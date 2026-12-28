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

import { mount } from '@vue/test-utils';
import { describe, expect, it } from 'vitest';

import { i18n } from '@/i18n';
import { parseLength } from '@/lib/time';

import DurationInput from '../DurationInput.vue';

// Stoney 2026-10-18: "Longest song, in seconds" needs to be minutes, don't make the user do math.
function field(modelValue: number, extra: Record<string, unknown> = {}) {
  return mount(DurationInput, {
    props: {
      modelValue,
      min: 10,
      max: 3600,
      ...extra,
    },
    global: { plugins: [i18n] },
  });
}

describe('DurationInput', () => {
  it('shows seconds from the API as minutes and seconds', () => {
    expect(field(270).get('input').element.value).toBe('4:30');
    expect(field(3600).get('input').element.value).toBe('60:00');
    expect(field(45).get('input').element.value).toBe('0:45');
  });

  it('sends seconds when the user types minutes and seconds', async () => {
    const wrapper = field(60);

    await wrapper.get('input').setValue('4:30');

    expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([270]);
  });

  it('reads bare digits as minutes', async () => {
    const wrapper = field(60);

    await wrapper.get('input').setValue('6');

    expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([360]);
  });

  it('sends NaN for text that is not a duration and flags the field', async () => {
    const wrapper = field(60);

    await wrapper.get('input').setValue('4:99');

    const sent = wrapper.emitted('update:modelValue')?.at(-1)?.[0];

    expect(Number.isNaN(sent)).toBe(true);
    expect(wrapper.get('input').attributes('aria-invalid')).toBeUndefined();

    await wrapper.get('input').trigger('blur');

    expect(wrapper.get('input').attributes('aria-invalid')).toBe('true');
  });

  it('flags a value outside min and max', async () => {
    const wrapper = field(60);

    await wrapper.get('input').setValue('0:05');
    await wrapper.get('input').trigger('blur');

    expect(wrapper.get('input').attributes('aria-invalid')).toBe('true');
  });

  it('follows a new value from the parent', async () => {
    const wrapper = field(60);

    await wrapper.setProps({ modelValue: 270 });

    expect(wrapper.get('input').element.value).toBe('4:30');
  });
});

describe('a length of days', () => {
  it('reads 1 day in place of 1440:00, and typing days sends seconds', async () => {
    const wrapper = field(86_400, { max: 1_209_600 });
    const input = wrapper.get('input');

    expect(input.element.value).toBe('1 day');

    await input.setValue('7 days');

    expect(wrapper.emitted('update:modelValue')?.at(-1)).toEqual([604_800]);
  });
});

describe('parseLength', () => {
  it('parses clocks, days and bare minutes, and rejects the rest', () => {
    expect(parseLength('4:30', 'en')).toBe(270);
    expect(parseLength(' 12:05 ', 'en')).toBe(725);
    expect(parseLength('25:00:00', 'en')).toBe(90_000);
    expect(parseLength('1440:00', 'en')).toBe(86_400);
    expect(parseLength('2 dagen', 'nl')).toBe(172_800);
    expect(parseLength('3', 'en')).toBe(180);
    expect(parseLength('4:5', 'en')).toBeNaN();
    expect(parseLength('abc', 'en')).toBeNaN();
    expect(parseLength('', 'en')).toBeNaN();
  });
});
