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

import type { JsonValue } from '@/lib/json';
import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import Alerts from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/alerts.vue';
import EventTicker from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/event_ticker.vue';

// Kick and YouTube events come in under the Twitch event names.
// The overlays must still use the words of the platform.
type Fields = Record<string, JsonValue>;
type Handler = (data: Fields, type: string) => void;

const handlers: Record<string, Handler> = {};
const wrappers: VueWrapper[] = [];

function stubSdk(saved: Record<string, string> = {}): void {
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

  // The ticker measures its band, and jsdom has no ResizeObserver.
  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe(): void {}
      unobserve(): void {}
      disconnect(): void {}
    },
  );
}

function open(widget: typeof Alerts | typeof EventTicker): VueWrapper {
  const wrapper = mount(widget);

  wrappers.push(wrapper);

  return wrapper;
}

async function send(type: string, fields: Fields): Promise<void> {
  const event = {
    userId: 'u1',
    displayName: 'Ana',
    ...fields,
  };

  handlers[type]!(event, type);
  await vi.advanceTimersByTimeAsync(50);
}

const superChat = {
  provider: 'youtube',
  bits: 550,
  amountDisplay: '$5.50',
} as const satisfies Fields;

const cases = [
  {
    name: 'Twitch bits',
    type: 'cheer',
    fields: { provider: 'twitch', bits: 100 },
    title: 'Ana cheered 100 bits!',
    detail: '',
    chip: 'Ana cheered 100',
  },
  {
    name: 'a cheer without a platform',
    type: 'cheer',
    fields: { bits: 100 },
    title: 'Ana cheered 100 bits!',
    detail: '',
    chip: 'Ana cheered 100',
  },
  {
    name: 'a Kick gift',
    type: 'cheer',
    fields: { provider: 'kick', bits: 100 },
    title: 'Ana sent 100 Kicks!',
    detail: '',
    chip: 'Ana sent 100 Kicks',
  },
  {
    name: 'a Super Chat',
    type: 'cheer',
    fields: superChat,
    title: 'Ana sent a Super Chat of $5.50!',
    detail: '',
    chip: 'Ana sent a Super Chat of $5.50',
  },
  {
    name: 'a Super Chat without a price',
    type: 'cheer',
    fields: { provider: 'youtube', bits: 550 },
    title: 'Ana sent a Super Chat!',
    detail: '',
    chip: 'Ana sent a Super Chat',
  },
  {
    name: 'a Super Sticker',
    type: 'cheer',
    fields: { ...superChat, imageUrl: 'https://example.com/sticker.png' },
    title: 'Ana sent a Super Sticker of $5.50!',
    detail: '',
    chip: 'Ana sent a Super Sticker of $5.50',
  },
  {
    name: 'a Twitch sub',
    type: 'subscription',
    fields: { provider: 'twitch', tier: '1000' },
    title: 'Ana just subscribed!',
    detail: 'Tier 1',
    chip: 'Ana subscribed',
  },
  {
    name: 'a Kick sub',
    type: 'subscription',
    fields: { provider: 'kick', tier: '1000' },
    title: 'Ana just subscribed!',
    detail: '',
    chip: 'Ana subscribed',
  },
  {
    name: 'a YouTube member',
    type: 'subscription',
    fields: { provider: 'youtube', tier: 'Super fan' },
    title: 'Ana became a member!',
    detail: 'Super fan',
    chip: 'Ana became a member',
  },
  {
    name: 'a Twitch resub',
    type: 'resub',
    fields: {
      provider: 'twitch',
      tier: '2000',
      months: 6,
    },
    title: 'Ana resubscribed!',
    detail: '6 months Tier 2',
    chip: 'Ana resubbed 6mo',
  },
  {
    name: 'a YouTube member milestone',
    type: 'resub',
    fields: {
      provider: 'youtube',
      tier: 'Super fan',
      months: 6,
    },
    title: 'Ana is still a member!',
    detail: '6 months Super fan',
    chip: 'Ana has been a member for 6mo',
  },
  {
    name: 'gifted Twitch subs',
    type: 'gift',
    fields: {
      provider: 'twitch',
      tier: '3000',
      count: 5,
    },
    title: 'Ana gifted 5 subs!',
    detail: 'Tier 3',
    chip: 'Ana gifted 5',
  },
  {
    name: 'gifted YouTube memberships',
    type: 'gift',
    fields: {
      provider: 'youtube',
      tier: 'Super fan',
      count: 5,
    },
    title: 'Ana gifted 5 memberships!',
    detail: 'Super fan',
    chip: 'Ana gifted 5 memberships',
  },
] as const satisfies readonly {
  name: string;
  type: string;
  fields: Fields;
  title: string;
  detail: string;
  chip: string;
}[];

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount());
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('an overlay names an event the way its platform does', () => {
  it.each(cases)('the alert for $name', async ({ type, fields, title, detail }) => {
    stubSdk();

    const wrapper = open(Alerts);

    await send(type, fields);

    const details = wrapper.findAll('.nnz-sub').map((line) => line.text());

    expect(wrapper.find('.nnz-title').text()).toBe(title);
    expect(details.join()).toBe(detail);
  });

  it.each(cases)('the ticker chip for $name', async ({ type, fields, chip }) => {
    stubSdk();

    const wrapper = open(EventTicker);

    await send(type, fields);

    expect(wrapper.find('.text').text()).toBe(chip);
  });

  it('fills {amount} in a custom text with the price of a Super Chat', async () => {
    stubSdk({ textTemplate: '{user}: {amount}' });

    const wrapper = open(Alerts);

    await send('cheer', superChat);

    expect(wrapper.find('.nnz-title').text()).toBe('Ana: $5.50');
  });

  it('never groups a new YouTube member with waiting Twitch subs', async () => {
    stubSdk();

    const wrapper = open(Alerts);

    await send('follow', { displayName: 'First' });
    await send('subscription', { displayName: 'Bea', tier: '1000' });
    await send('subscription', { provider: 'youtube', displayName: 'Cas' });
    await vi.advanceTimersByTimeAsync(6500);

    expect(wrapper.find('.nnz-title').text()).toBe('Bea just subscribed!');

    await vi.advanceTimersByTimeAsync(6500);

    expect(wrapper.find('.nnz-title').text()).toBe('Cas became a member!');
  });
});
