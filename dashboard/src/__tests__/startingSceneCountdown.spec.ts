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

import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { nextTick } from 'vue';

import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import StartingScene from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/scene_starting.vue';

let wrapper: VueWrapper;

function mountScene(saved: { minutes?: number; startTime?: string }): void {
  vi.stubGlobal('NomNomz', widgetSettingsHost(saved));
  wrapper = mount(StartingScene);
}

beforeEach(() => {
  vi.useFakeTimers();
  // Ten past midnight, on the clock of the computer that runs OBS.
  vi.setSystemTime(new Date(2026, 11, 28, 0, 10));
});

afterEach(() => {
  wrapper.unmount();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('the countdown of the starting scene', () => {
  it('counts the minutes again when OBS puts the scene on screen', async () => {
    mountScene({ minutes: 5 });
    vi.advanceTimersByTime(180_000);
    await nextTick();

    expect(wrapper.find('.clock').text()).toBe('02:00');

    window.dispatchEvent(new CustomEvent('obsSourceActiveChanged', { detail: { active: true } }));
    await nextTick();

    expect(wrapper.find('.clock').text()).toBe('05:00');
  });

  it('counts down to a start time of today', () => {
    mountScene({ startTime: '01:10' });

    expect(wrapper.find('.clock').text()).toBe('01:00:00');
  });

  it('says the time is up when the start time passed just before midnight', () => {
    mountScene({ startTime: '23:50' });

    expect(wrapper.find('.done').text()).toBe('Any moment now');
  });
});
