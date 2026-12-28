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

import type { JsonValue } from '@/lib/json';
import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import Alerts from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/alerts.vue';
import GoalBar from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/goal_bar.vue';
import Labels from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/labels.vue';
import TopCheerers from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/top_cheerers.vue';

// A Super Chat and a Kick gift come in as a cheer. Their number is money or Kicks, never bits.
type Fields = Record<string, JsonValue>;
type Handler = (data: Fields, type: string) => void;
type Widget = typeof Alerts | typeof GoalBar | typeof Labels | typeof TopCheerers;

const handlers: Record<string, Handler> = {};
const wrappers: VueWrapper[] = [];

function open(widget: Widget, saved: Record<string, string> = {}): VueWrapper {
  const sdk = {
    ...widgetSettingsHost(saved),
    on: (type: string, handler: Handler) => {
      handlers[type] = handler;

      return sdk;
    },
    off: () => sdk,
    image: (url: string) => url,
  };

  vi.stubGlobal('NomNomz', sdk);

  const wrapper = mount(widget);

  wrappers.push(wrapper);

  return wrapper;
}

async function send(type: string, fields: Fields): Promise<void> {
  handlers[type]!(fields, type);
  await vi.advanceTimersByTimeAsync(50);
  await nextTick();
}

const superChat = {
  provider: 'youtube',
  userId: 'y1',
  displayName: 'Cat',
  bits: 550,
} as const satisfies Fields;

const kickGift = {
  provider: 'kick',
  userId: 'k1',
  displayName: 'Amy',
  bits: 100,
} as const satisfies Fields;

function twitchBits(bits: number): Fields {
  return {
    provider: 'twitch',
    userId: 't1',
    displayName: 'Bob',
    bits,
  };
}

async function sendMixedCheers(): Promise<void> {
  await send('cheer', twitchBits(100));
  await send('cheer', superChat);
  await send('cheer', kickGift);
  await send('cheer', twitchBits(50));
}

const boards = [
  {
    name: 'the goal bar',
    widget: GoalBar,
    saved: { metric: 'bits' },
    reloadType: 'goal',
    reload: {
      metric: 'bits',
      value: 150,
      target: 100,
    },
    total: '150',
  },
  {
    name: 'the top cheerers',
    widget: TopCheerers,
    saved: {},
    reloadType: 'cheer',
    reload: twitchBits(150),
    total: '150',
  },
] as const satisfies readonly {
  name: string;
  widget: Widget;
  saved: Record<string, string>;
  reloadType: string;
  reload: Fields;
  total: string;
}[];

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount());
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('an overlay counts Twitch bits only', () => {
  it.each(boards)('$name shows live what it shows after a reload', async (board) => {
    const live = open(board.widget, board.saved);

    await sendMixedCheers();

    const shownLive = live.text();
    const reloaded = open(board.widget, board.saved);

    await send(board.reloadType, board.reload);

    expect(shownLive).toContain(board.total);
    expect(shownLive).not.toContain('Cat');
    expect(shownLive).not.toContain('Amy');
    expect(reloaded.text()).toBe(shownLive);
  });

  it('the top cheerer label keeps the Twitch cheerer', async () => {
    const wrapper = open(Labels, { label: 'top_cheerer' });

    await send('cheer', twitchBits(100));

    const shownForBits = wrapper.text();

    await send('cheer', superChat);
    await send('cheer', kickGift);

    expect(shownForBits).toContain('Bob');
    expect(wrapper.text()).toBe(shownForBits);
  });

  it('the minimum bits of an alert does not hold back money or Kicks', async () => {
    const wrapper = open(Alerts, { minBits: '1000' });

    await send('cheer', twitchBits(100));

    expect(wrapper.find('.nnz-title').exists()).toBe(false);

    await send('cheer', superChat);

    expect(wrapper.find('.nnz-title').text()).toBe('Cat sent a Super Chat!');

    await vi.advanceTimersByTimeAsync(6500);
    await send('cheer', kickGift);

    expect(wrapper.find('.nnz-title').text()).toBe('Amy sent 100 Kicks!');
  });
});
