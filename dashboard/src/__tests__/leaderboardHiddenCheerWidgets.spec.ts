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
import { afterEach, describe, expect, it, vi } from 'vitest';

import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import Labels from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/labels.vue';
import TopCheerers from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/top_cheerers.vue';

type Handler = (data: unknown, type: string) => void;

const handlers: Record<string, Handler> = {};
const wrappers: VueWrapper[] = [];

function stubSdk(saved: Record<string, string>): void {
  const sdk = {
    ...widgetSettingsHost(saved),
    on: (type: string, handler: Handler) => {
      handlers[type] = handler;

      return sdk;
    },
    off: () => sdk,
    data: {},
    image: (url: string) => url,
  };

  vi.stubGlobal('NomNomz', sdk);
}

function cheer(displayName: string, bits: number, leaderboardHidden: boolean): void {
  handlers.cheer!(
    {
      displayName,
      bits,
      leaderboardHidden,
    },
    'cheer',
  );
}

afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount());
  vi.unstubAllGlobals();
});

describe('a cheer from a viewer who opted out of the leaderboards', () => {
  it('is not ranked by the top cheerers list, and drops the name it had', async () => {
    stubSdk({});

    const wrapper = mount(TopCheerers);

    wrappers.push(wrapper);

    cheer('Bramble', 900, false);
    cheer('Clover', 100, false);
    cheer('Bramble', 50, true);
    await wrapper.vm.$nextTick();

    expect(wrapper.text()).not.toContain('Bramble');
  });

  it('is not named by the top cheerer label', async () => {
    stubSdk({ label: 'top_cheerer' });

    const wrapper = mount(Labels);

    wrappers.push(wrapper);

    cheer('Bramble', 900, false);
    cheer('Bramble', 50, true);
    await wrapper.vm.$nextTick();

    expect(wrapper.text()).not.toContain('Bramble');
  });
});
