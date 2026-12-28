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

import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ref } from 'vue';

import { i18n } from '@/i18n';

import AudioMixPanel from '../components/AudioMixPanel.vue';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

type Put = { path: string; body: unknown };

const puts: Put[] = [];
let refuseWith: string | null = null;
let writable: boolean = true;

const stored = {
  masterVolume: 80,
  ttsVolume: 60,
  defaultMasterVolume: 100,
  defaultTtsVolume: 100,
  musicDuckPercent: 70,
  defaultMusicDuckPercent: 100,
  minVolume: 0,
  maxVolume: 100,
};

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => writable }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async () => ({
      data: { data: stored },
      response: { status: 200, ok: true },
    }),
    PUT: async (path: string, init: { body?: unknown }) => {
      puts.push({ path, body: init.body });

      return refuseWith === null
        ? {
            data: { data: { ...stored, ...(init.body as object) } },
            response: { status: 200, ok: true },
          }
        : { error: { message: refuseWith }, response: { status: 400, ok: false } };
    },
  },
}));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  puts.length = 0;
  refuseWith = null;
  writable = true;
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('nl', nl);
  i18n.global.locale.value = 'en';

  vi.stubGlobal(
    'ResizeObserver',
    class {
      observe(): void {}
      unobserve(): void {}
      disconnect(): void {}
    },
  );
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.unstubAllGlobals();
});

async function open(): Promise<VueWrapper> {
  mounted = mount(AudioMixPanel, {
    attachTo: document.body,
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: new QueryClient() }]] },
  });

  await flushPromises();

  return mounted;
}

async function type(wrapper: VueWrapper, field: string, value: string): Promise<void> {
  const input = wrapper.find(`input[data-audio-mix="${field}"]`);

  await input.setValue(value);
  await input.trigger('blur');
  await flushPromises();
}

describe('AudioMixPanel', () => {
  it('shows the saved volumes and names the default the server sent', async () => {
    const wrapper = await open();

    const master = wrapper.find<HTMLInputElement>('input[data-audio-mix="masterVolume"]');
    const tts = wrapper.find<HTMLInputElement>('input[data-audio-mix="ttsVolume"]');

    const duck = wrapper.find<HTMLInputElement>('input[data-audio-mix="musicDuckPercent"]');

    expect(master.element.value).toBe('80');
    expect(tts.element.value).toBe('60');
    expect(duck.element.value).toBe('70');

    expect(wrapper.findAll('[data-row-hint]').map((hint) => hint.text())).toEqual([
      'Default 100',
      'Default 100',
      'Default 100',
    ]);
  });

  it('titles the panel as the music against bot audio levels, in both languages', async () => {
    const wrapper = await open();

    expect(wrapper.find('[data-view="audio-mix"]').text()).toContain('Music vs Bot audio levels');
    expect(nl.dashboard.overlays.audioMix.title).toBe('Muziek- en botaudioniveaus');
  });

  it('names each slider thumb, not only the slider root', async () => {
    const wrapper = await open();

    const names = wrapper.findAll('[role="slider"]').map((thumb) => thumb.attributes('aria-label'));

    expect(names).toEqual(['Master volume', 'Voice volume', 'Music duck percent']);
  });

  it('sends both volumes in one write when one field changes', async () => {
    const wrapper = await open();

    await type(wrapper, 'masterVolume', '40');

    expect(puts).toEqual([
      {
        path: '/api/v{version}/audio-mix',
        body: {
          masterVolume: 40,
          ttsVolume: 60,
          musicDuckPercent: 70,
        },
      },
    ]);
  });

  it('writes the platform defaults the server sent when Reset to defaults is pressed', async () => {
    const wrapper = await open();

    await wrapper.get('[data-action="reset-defaults"]').trigger('click');
    await flushPromises();

    expect(puts[0]?.body).toEqual({
      masterVolume: 100,
      ttsVolume: 100,
      musicDuckPercent: 100,
    });
  });

  it('keeps Reset to defaults disabled while every volume already sits at its default', async () => {
    Object.assign(stored, {
      masterVolume: 100,
      ttsVolume: 100,
      musicDuckPercent: 100,
    });

    const wrapper = await open();

    expect(wrapper.get('[data-action="reset-defaults"]').attributes('disabled')).toBeDefined();

    Object.assign(stored, {
      masterVolume: 80,
      ttsVolume: 60,
      musicDuckPercent: 70,
    });
  });

  it('keeps a typed value inside the limits the server sent', async () => {
    const wrapper = await open();

    await type(wrapper, 'ttsVolume', '150');

    expect(puts[0]?.body).toEqual({
      masterVolume: 80,
      ttsVolume: 100,
      musicDuckPercent: 70,
    });
  });

  it('saves the music duck percent with both volumes and keeps it inside 0-100', async () => {
    const wrapper = await open();

    await type(wrapper, 'musicDuckPercent', '250');

    expect(puts[0]?.body).toEqual({
      masterVolume: 80,
      ttsVolume: 60,
      musicDuckPercent: 100,
    });
  });

  it('mutes without losing the chosen volume and turns the sound back on', async () => {
    const wrapper = await open();
    const mute = wrapper.find('[data-action="mute"]');
    const master = wrapper.find<HTMLInputElement>('input[data-audio-mix="masterVolume"]');

    await mute.trigger('click');
    await flushPromises();

    expect(puts[0]?.body).toEqual({
      masterVolume: 80,
      ttsVolume: 60,
      isMuted: true,
    });

    expect(master.element.value).toBe('80');
    expect(mute.attributes('aria-pressed')).toBe('true');

    await mute.trigger('click');
    await flushPromises();

    expect(puts[1]?.body).toEqual({
      masterVolume: 80,
      ttsVolume: 60,
      isMuted: false,
    });
  });

  it('shows the translated server refusal on the field it names and nowhere else', async () => {
    refuseWith = 'audio_mix_tts_volume_out_of_range';

    const wrapper = await open();

    await type(wrapper, 'ttsVolume', '30');

    const shown = wrapper.find('[data-audio-mix-error="ttsVolume"]');

    const wanted = en.dashboard.overlays.audioMix.errors.audio_mix_tts_volume_out_of_range;

    expect(shown.text()).toBe(wanted);
    expect(wrapper.find('[data-audio-mix-error="masterVolume"]').exists()).toBe(false);
  });

  it('hides the duck row and leaves the percent out of the write when the server sends none', async () => {
    const kept = stored.musicDuckPercent;

    Object.assign(stored, { musicDuckPercent: undefined });

    const wrapper = await open();

    expect(wrapper.find('input[data-audio-mix="musicDuckPercent"]').exists()).toBe(false);

    await type(wrapper, 'masterVolume', '40');

    Object.assign(stored, { musicDuckPercent: kept });

    expect(JSON.parse(JSON.stringify(puts[0]?.body))).toEqual({ masterVolume: 40, ttsVolume: 60 });
  });

  it('has a Dutch text for both refusal keys', () => {
    const keys = Object.keys(en.dashboard.overlays.audioMix.errors);

    expect(keys.sort()).toEqual([
      'audio_mix_master_volume_out_of_range',
      'audio_mix_tts_volume_out_of_range',
    ]);

    expect(Object.keys(nl.dashboard.overlays.audioMix.errors).sort()).toEqual(keys.sort());
  });

  it('cannot be edited without the permission to write', async () => {
    writable = false;

    const wrapper = await open();

    expect(
      wrapper.find('input[data-audio-mix="masterVolume"]').attributes('disabled'),
    ).toBeDefined();

    expect(wrapper.find('input[data-audio-mix="ttsVolume"]').attributes('disabled')).toBeDefined();

    expect(
      wrapper.find('input[data-audio-mix="musicDuckPercent"]').attributes('disabled'),
    ).toBeDefined();
  });
});
