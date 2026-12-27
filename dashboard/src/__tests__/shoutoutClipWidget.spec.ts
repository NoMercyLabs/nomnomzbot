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
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import ShoutoutClip from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/shoutout_clip.vue';
import { StubPlayer, stubPlayerScript } from './stubClipPlayer';

// The widget plays the clip of a shoutout target through the same clip controller as media_share. The overlay SDK
// (`NomNomz`) and the vendored player script (`window.NomNomzPlayer`) are the outside world, stubbed here.
type Handler = (data: unknown) => void;

const handlers: Record<string, Handler> = {};

const sdk = {
  ...widgetSettingsHost(),
  on: (type: string, cb: Handler): void => {
    handlers[type] = cb;
  },
  off: (type: string): void => {
    delete handlers[type];
  },
  loadClipPlayer: () => Promise.resolve(stubPlayerScript(() => player)),
};

let player: StubPlayer;
let wrapper: VueWrapper;

function playClip(clipId: string): void {
  handlers['shoutout_clip_play']!({
    clipId,
    title: 'Made up clip',
    creatorName: 'madeupclipper',
    broadcasterName: 'MadeUpRaider',
    embedUrl: `https://clips.twitch.tv/${clipId}`,
    durationSeconds: 24,
  });
}

function cardHidden(): boolean {
  return wrapper.find('.nnz-shoutoutclip').classes().includes('is-hidden');
}

beforeEach(() => {
  vi.useFakeTimers();
  player = new StubPlayer();
  vi.stubGlobal('NomNomz', sdk);

  wrapper = mount(ShoutoutClip, { attachTo: document.body });
});

afterEach(() => {
  wrapper.unmount();
  vi.useRealTimers();
  vi.unstubAllGlobals();
  Reflect.deleteProperty(window, 'NomNomzPlayer');
});

describe('shoutout clip widget: the clip of the shoutout target', () => {
  it('queues the clip link, plays it, and shows the title and who clipped it', async () => {
    playClip('MadeUpClipSlug-abc');
    await flushPromises();

    expect(player.item()?.url).toBe('https://clips.twitch.tv/MadeUpClipSlug-abc');
    expect(player.calls).toContain('play');
    expect(cardHidden()).toBe(false);
    expect(wrapper.find('.clip-title').text()).toBe('Made up clip');
    expect(wrapper.find('.credit').text()).toBe('Clipped by madeupclipper');
  });

  it('hides the card and clears the text when the clip ends', async () => {
    playClip('MadeUpClipSlug-abc');
    await flushPromises();
    player.emit('ended');
    await flushPromises();

    expect(cardHidden()).toBe(true);
    expect(wrapper.find('.clip-title').exists()).toBe(false);
    expect(wrapper.find('.credit').exists()).toBe(false);
  });

  it('keeps the card hidden when the clip never starts', async () => {
    player.playsAtOnce = false;
    playClip('MadeUpClipSlug-abc');
    await flushPromises();

    expect(cardHidden()).toBe(true);

    await vi.advanceTimersByTimeAsync(20_100);

    expect(cardHidden()).toBe(true);
    expect(wrapper.find('.clip-title').exists()).toBe(false);
  });

  it('plays a second clip from the top after the first one ended', async () => {
    playClip('MadeUpClipSlug-abc');
    await flushPromises();
    player.emit('ended');
    playClip('MadeUpClipSlug-two');
    await flushPromises();

    expect(player.item()?.url).toBe('https://clips.twitch.tv/MadeUpClipSlug-two');
    expect(player.queued).toHaveLength(2);
    expect(cardHidden()).toBe(false);
  });

  it('takes the clip off screen when a lockdown starts', async () => {
    playClip('MadeUpClipSlug-abc');
    await flushPromises();

    expect(cardHidden()).toBe(false);

    handlers.retract!({ reason: 'lockdown' });
    await flushPromises();

    expect(cardHidden()).toBe(true);
    expect(wrapper.find('.clip-title').exists()).toBe(false);
  });
});
