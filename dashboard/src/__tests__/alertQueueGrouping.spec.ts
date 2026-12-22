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

import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import Alerts from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/alerts.vue';
import RedemptionAlert from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/redemption_alert.vue';

// A burst of follows must not fill the alerts for minutes. Cards that wait are grouped, and old ones are dropped.
type Handler = (data: unknown, type: string) => void;

const handlers: Record<string, Handler> = {};

const sdk = {
  on: (type: string, cb: Handler) => {
    handlers[type] = cb;

    return sdk;
  },
  off: (type: string) => {
    delete handlers[type];

    return sdk;
  },
  image: (url: string) => url,
};

const wrappers: VueWrapper[] = [];

/** Adds the title on screen to the list when it differs from the last one seen. */
function noteTitle(wrapper: VueWrapper, titles: string[]): void {
  const title = wrapper.find('.nnz-title');
  const text = title.exists()
    ? title.text()
    : '';

  if (text && titles.at(-1) !== text) {
    titles.push(text);
  }
}

/** Watches the card for the given time and adds each distinct title in the order it showed. */
async function watchTitles(
  wrapper: VueWrapper,
  forMs: number,
  titles: string[] = [],
): Promise<string[]> {
  for (let elapsed = 0; elapsed < forMs; elapsed += 500) {
    noteTitle(wrapper, titles);
    await vi.advanceTimersByTimeAsync(500);
  }

  return titles;
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.stubGlobal('NomNomz', { ...sdk, ...widgetSettingsHost() });
});

afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount());
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('the alerts widget groups a burst of follows', () => {
  it('plays 50 follows in ten seconds as a few grouped cards that end within a minute', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);

    // The card on screen is noted during the burst too: the first follow plays and ends while the rest arrive.
    const burstTitles: string[] = [];

    for (let i = 0; i < 50; i += 1) {
      handlers.follow!({ userId: `u${i}`, displayName: `Viewer${i}` }, 'follow');
      noteTitle(wrapper, burstTitles);
      await vi.advanceTimersByTimeAsync(200);
    }

    const titles = await watchTitles(wrapper, 50_000, burstTitles);

    expect(titles.length).toBeLessThanOrEqual(5);
    expect(titles[0]).toBe('Viewer0 just followed!');
    expect(titles.some((title) => /and \d+ others just followed!/.test(title))).toBe(true);
    expect(wrapper.find('.nnz-title').exists()).toBe(false);
  });

  it('plays a single follow as before', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);
    handlers.follow!({ userId: 'u1', displayName: 'Solo' }, 'follow');
    await vi.advanceTimersByTimeAsync(50);

    expect(wrapper.find('.nnz-title').text()).toBe('Solo just followed!');
  });

  it('drops the oldest waiting cards of a kind that cannot be grouped', async () => {
    const wrapper = mount(Alerts);

    wrappers.push(wrapper);

    for (let i = 0; i < 30; i += 1) {
      handlers.cheer!({
        userId: `c${i}`,
        displayName: `Cheerer${i}`,
        bits: 100,
      }, 'cheer');
    }

    const titles = await watchTitles(wrapper, 90_000);

    expect(titles.length).toBeLessThanOrEqual(9);
    expect(titles.at(-1)).toContain('Cheerer29');
  });
});

describe('the redemption alert groups a burst of the same reward', () => {
  it('plays 50 redemptions of one reward as a few cards within a minute', async () => {
    const wrapper = mount(RedemptionAlert);

    wrappers.push(wrapper);

    const burstTitles: string[] = [];

    for (let i = 0; i < 50; i += 1) {
      handlers.reward_redeemed!({
        userDisplayName: `Viewer${i}`,
        rewardId: 'r1',
        rewardTitle: 'Hydrate',
        cost: 100,
      }, 'reward_redeemed');

      noteTitle(wrapper, burstTitles);
      await vi.advanceTimersByTimeAsync(200);
    }

    const titles = await watchTitles(wrapper, 50_000, burstTitles);

    expect(titles.length).toBeLessThanOrEqual(5);
    expect(titles[0]).toBe('Viewer0 redeemed Hydrate!');
    expect(titles.some((title) => /and \d+ others redeemed Hydrate!/.test(title))).toBe(true);
  });

  it('plays a single redemption as before', async () => {
    const wrapper = mount(RedemptionAlert);

    wrappers.push(wrapper);

    handlers.reward_redeemed!({
      userDisplayName: 'Solo',
      rewardId: 'r1',
      rewardTitle: 'Hydrate',
      cost: 100,
    }, 'reward_redeemed');

    await vi.advanceTimersByTimeAsync(50);

    expect(wrapper.find('.nnz-title').text()).toBe('Solo redeemed Hydrate!');
  });
});
