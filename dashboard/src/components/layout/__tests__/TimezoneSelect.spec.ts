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

import { flushPromises, mount } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';
import { createI18n } from 'vue-i18n';

import TimezoneSelect, { timezoneChoices } from '@/components/layout/TimezoneSelect.vue';

const zones = ['Africa/Cairo', 'Europe/Amsterdam', 'Europe/Berlin'];

function label(zone: string): string {
  return `Detected: ${zone}`;
}

afterEach(() => {
  document.body.innerHTML = '';
});

describe('the timezone choices', () => {
  it('put the detected zone first under its Detected label, once', () => {
    const choices = timezoneChoices(zones, 'Europe/Berlin', '', label);

    expect(choices[0]).toEqual({ value: 'Europe/Berlin', label: 'Detected: Europe/Berlin' });
    expect(choices.filter((choice) => choice.value === 'Europe/Berlin')).toHaveLength(1);

    expect(choices.map((choice) => choice.value)).toEqual([
      'Europe/Berlin',
      'Africa/Cairo',
      'Europe/Amsterdam',
    ]);
  });

  it('keep a saved zone this browser does not list, and leave the IANA id as the value', () => {
    const choices = timezoneChoices(zones, 'Europe/Berlin', 'Etc/Legacy', label);

    expect(choices[1]).toEqual({ value: 'Etc/Legacy', label: 'Etc/Legacy' });
  });

  it('filter by the typed text on the IANA id', () => {
    const matches = timezoneChoices(zones, 'Europe/Berlin', '', label).filter((choice) =>
      choice.value.toLowerCase().includes('ams'));

    expect(matches.map((choice) => choice.value)).toEqual(['Europe/Amsterdam']);
  });
});

describe('the timezone picker', () => {
  it('shows no zone while the value is empty, and one pick of the detected zone emits it', async () => {
    const detected = Intl.DateTimeFormat().resolvedOptions().timeZone;
    const timezone = { placeholder: 'Not set (UTC)', detected: 'Detected: {zone}' };
    const i18n = createI18n({
      legacy: false,
      locale: 'en',
      messages: { en: { dashboard: { settings: { basics: { timezone } } } } },
    });
    const wrapper = mount(TimezoneSelect, {
      attachTo: document.body,
      props: { modelValue: '' },
      global: { plugins: [i18n] },
    });
    const trigger = wrapper.get('[role="combobox"]');

    expect(trigger.text()).toBe('Not set (UTC)');

    await trigger.trigger('click');
    await flushPromises();
    document.body.querySelector<HTMLElement>(`[data-option="${detected}"]`)!.click();
    await flushPromises();

    expect(wrapper.emitted('update:modelValue')).toEqual([[detected]]);
  });
});
