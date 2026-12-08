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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, describe, expect, it } from 'vitest';

import type { StreamRecap } from '@/api/streamRecaps';

import RecapPreview from '../RecapPreview.vue';

const recap = {
  streamId: 's1',
  stats: {
    stream: {
      id: 's1',
      startedAt: '2026-10-18T18:00:00Z',
      endedAt: '2026-10-18T21:00:00Z',
    },
    duration: 10_800,
    bits: { total: 500, top: [{ name: 'TestCheerer', count: 500 }] },
    topChatters: [{ name: 'TestChatter', count: 12 }],
  },
} as unknown as StreamRecap;

let wrapper: VueWrapper | undefined;

async function draw(settings: Record<string, unknown>): Promise<VueWrapper> {
  wrapper = mount(RecapPreview, { props: {
    recap,
    size: { width: 1920, height: 1080 },
    settings,
  } });

  await flushPromises();

  return wrapper;
}

afterEach(() => wrapper?.unmount());

describe('the recap preview draws with the saved settings of the overlay', () => {
  it('uses the saved layout, words, color and switches', async () => {
    const drawn = await draw({
      layout: 'grid',
      labels: { title: 'My night' },
      accentColor: '#123456',
      showBits: false,
    });
    const root = drawn.get('.recap');

    expect(root.attributes('data-layout')).toBe('grid');
    expect(root.attributes('style')).toContain('--nnz-accent: #123456');
    expect(drawn.get('h1').text()).toBe('My night');
    expect(drawn.get('[data-block="chatters"]').text()).toContain('TestChatter');
    // A word the saved labels do not have keeps its default.
    expect(drawn.get('[data-block="chatters"] .label').text()).toBe('Top chatters');
    expect(drawn.find('[data-block="bits"]').exists()).toBe(false);
  });

  it('draws the credits as one still, whatever roll the overlay saved', async () => {
    const drawn = await draw({
      layout: 'credits',
      roll: true,
      holdSeconds: 1,
    });

    expect(drawn.get('.recap').attributes('data-motion')).toBe('fit');
    expect(drawn.findAll('.track')).toHaveLength(1);
    expect(drawn.get('[data-section="bits"]').text()).toContain('TestCheerer');
  });

  it('leaves the saved settings as they are', async () => {
    const settings = { layout: 'grid' };

    await draw(settings);

    expect(settings).toEqual({ layout: 'grid' });
  });
});
