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

import { obsInputsKey, type ObsInput } from '@/api/obs';
import type { ObsSceneSoundDelay } from '@/api/obsSceneSoundDelays';
import { i18n } from '@/i18n';
import { merge } from '@/lib/array';

import AudioPanel from '../components/AudioPanel.vue';
import en from '../i18n/en.json';

type Post = { path: string; body: unknown };

const posts: Post[] = [];
const toasts: string[] = [];
const undos: (() => void)[] = [];
let refuse: boolean = false;
let delayInObs: number = 40;
let liveScene: string | null = 'Gaming';
let savedDelays: readonly ObsSceneSoundDelay[] = [];

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({ known: ref(true), can: (): boolean => true }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

vi.mock('vue-sonner', () => ({
  toast: {
    error: (message: string) => toasts.push(message),
    success: (_message: string, options: { action: { onClick: () => void } }) =>
      undos.push(options.action.onClick),
    dismiss: () => undefined,
  },
}));

const refusal = { error: { message: 'OBS said no' }, response: { status: 500, ok: false } };
const accepted = { data: { data: {} }, response: { status: 200, ok: true } };

function answerOf(path: string) {
  if (path.endsWith('/obs/state')) {
    return {
      currentScene: liveScene,
      streaming: true,
      recording: false,
      recordPaused: false,
      replayBufferActive: false,
    };
  }

  if (path.endsWith('/obs/scene-sound-delays'))
    return [...savedDelays];

  return [
    {
      name: 'Mic',
      kind: 'wasapi_input_capture',
      muted: false,
      volumeDb: -6,
      syncOffsetMs: delayInObs,
    },
    {
      name: 'Logo',
      kind: 'image_source',
      muted: null,
      volumeDb: null,
    },
  ];
}

function without(sceneName: string, inputName: string): ObsSceneSoundDelay[] {
  return savedDelays.filter((delay) =>
    delay.sceneName !== sceneName || delay.inputName !== inputName);
}

vi.mock('@/api/client', () => ({
  client: {
    use: () => undefined,
    GET: async (path: string) => ({
      data: { data: answerOf(path) },
      response: { status: 200, ok: true },
    }),
    POST: async (path: string, init: { body?: unknown }) => {
      posts.push({ path, body: init.body });

      return refuse
        ? refusal
        : accepted;
    },
    PUT: async (_path: string, init: { body: ObsSceneSoundDelay }) => {
      if (refuse)
        return refusal;

      const others = without(init.body.sceneName, init.body.inputName);

      savedDelays = merge(others, [init.body]);

      return accepted;
    },
    DELETE: async (
      _path: string,
      init: { params: { query: { sceneName: string; inputName: string } } },
    ) => {
      if (refuse)
        return refusal;

      savedDelays = without(init.params.query.sceneName, init.params.query.inputName);

      return accepted;
    },
  },
}));

let mounted: VueWrapper | null = null;
let queries: QueryClient;

beforeEach(() => {
  posts.length = 0;
  toasts.length = 0;
  undos.length = 0;
  refuse = false;
  delayInObs = 40;
  liveScene = 'Gaming';
  savedDelays = [];
  queries = new QueryClient();
  i18n.global.mergeLocaleMessage('en', en);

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
  vi.useRealTimers();
});

async function show(): Promise<void> {
  mounted = mount(AudioPanel, {
    attachTo: document.body,
    props: { offline: false },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient: queries }]] },
  });

  await flushPromises();
}

function cached(): ObsInput[] | undefined {
  return queries.getQueryData<ObsInput[]>(obsInputsKey('c1'));
}

describe('AudioPanel', () => {
  it('lists only inputs that carry audio, with the dB level', async () => {
    await show();

    const rows = document.body.querySelectorAll('[data-obs-input]');

    expect(rows).toHaveLength(1);
    expect(rows[0]?.getAttribute('data-obs-input')).toBe('Mic');
    expect(rows[0]?.textContent).toContain('-6.0 dB');
  });

  it('gives the name its own shrinkable line and puts the slider beneath it, so a narrow panel never stacks the letters', async () => {
    await show();

    const row = document.body.querySelector('[data-obs-input="Mic"]');
    const name = row?.querySelector('[data-slot="obs-input-name"]');
    const slider = row?.querySelector('[role="slider"]')?.closest('[data-slot="slider"]') ?? row?.querySelector('[role="slider"]');

    expect(name?.textContent?.trim()).toBe('Mic');
    expect(name?.classList.contains('truncate')).toBe(true);
    expect(name?.parentElement?.contains(slider ?? null)).toBe(false);
  });

  it('shows the offline text while the OBS link is off', async () => {
    mounted = mount(AudioPanel, {
      attachTo: document.body,
      props: { offline: true },
      global: { plugins: [i18n, [VueQueryPlugin, { queryClient: queries }]] },
    });

    await flushPromises();

    expect(document.body.querySelector('[data-obs-input]')).toBeNull();
    expect(document.body.textContent).toContain(en.dashboard.obs.audio.offline);
  });

  it('the mute button posts the new state and flips the row at once', async () => {
    await show();

    document.body.querySelector<HTMLButtonElement>('[data-obs-mute="Mic"]')?.click();
    await flushPromises();

    expect(posts).toEqual([
      {
        path: '/api/v{version}/channels/{channelId}/obs/inputs/mute',
        body: {
          inputName: 'Mic',
          muted: true,
        },
      },
    ]);

    expect(cached()?.[0]?.muted).toBe(true);

    expect(document.body.querySelector('[data-obs-mute="Mic"]')?.getAttribute('aria-pressed')).toBe(
      'true',
    );
  });

  it('a refused mute rolls the row back and toasts the error', async () => {
    await show();

    refuse = true;
    document.body.querySelector<HTMLButtonElement>('[data-obs-mute="Mic"]')?.click();
    await flushPromises();

    expect(cached()?.[0]?.muted).toBe(false);
    expect(toasts).toHaveLength(1);
  });

  it('a burst of slider moves posts one volume write with the last value', async () => {
    vi.useFakeTimers();
    await show();

    const slider = mounted?.findComponent({ name: 'SliderRoot' });

    slider?.vm.$emit('update:modelValue', [-12]);
    slider?.vm.$emit('update:modelValue', [-18]);
    slider?.vm.$emit('update:modelValue', [-24]);
    await vi.advanceTimersByTimeAsync(400);
    await flushPromises();

    expect(posts).toEqual([
      {
        path: '/api/v{version}/channels/{channelId}/obs/inputs/volume',
        body: {
          inputName: 'Mic',
          volumeDb: -24,
        },
      },
    ]);

    expect(cached()?.[0]?.volumeDb).toBe(-24);
  });

  it('a refused volume write puts the old level back and toasts', async () => {
    vi.useFakeTimers();
    await show();

    refuse = true;
    mounted?.findComponent({ name: 'SliderRoot' }).vm.$emit('update:modelValue', [-30]);
    await vi.advanceTimersByTimeAsync(400);
    await flushPromises();

    expect(cached()?.[0]?.volumeDb).toBe(-6);
    expect(toasts).toHaveLength(1);
  });
});

function part<T extends Element = HTMLButtonElement>(selector: string): T {
  const found = document.body.querySelector<T>(selector);

  if (!found)
    throw new Error(`Nothing on the page matches ${selector}`);

  return found;
}

async function openDelay(): Promise<void> {
  vi.useFakeTimers();
  await show();

  part('[data-obs-delay-open="Mic"]').click();
  await vi.advanceTimersByTimeAsync(50);
  await flushPromises();
}

async function writeOut(): Promise<void> {
  await vi.advanceTimersByTimeAsync(400);
  await flushPromises();
}

function delayWrite(syncOffsetMs: number): Post {
  return {
    path: '/api/v{version}/channels/{channelId}/obs/inputs/sync-offset',
    body: { inputName: 'Mic', syncOffsetMs },
  };
}

describe('the sound delay of an input', () => {
  it.each([
    ['early', 50],
    ['late', 30],
  ])('"Sound is %s" moves a delay of 40 ms to %i ms', async (button, expected) => {
    await openDelay();

    part(`[data-obs-delay-${button}]`).click();
    await writeOut();

    expect(posts).toEqual([delayWrite(expected)]);
    expect(cached()?.[0]?.syncOffsetMs).toBe(expected);
    expect(part('[data-obs-delay="Mic"]').textContent).toContain(`${expected} ms`);
  });

  it.each([
    ['early', 19_995, 20_000],
    ['late', -945, -950],
  ])('"Sound is %s" stops at the limit of OBS', async (button, start, limit) => {
    delayInObs = start;
    await openDelay();

    part(`[data-obs-delay-${button}]`).click();
    await writeOut();

    expect(posts).toEqual([delayWrite(limit)]);
    expect(part(`[data-obs-delay-${button}]`).disabled).toBe(true);
  });

  it('a typed delay past the limit is sent as the limit', async () => {
    await openDelay();

    const field = part<HTMLInputElement>('[data-obs-delay-field]');

    field.value = '99999';
    field.dispatchEvent(new Event('input'));
    await flushPromises();
    field.dispatchEvent(new Event('blur'));
    await writeOut();

    expect(posts).toEqual([delayWrite(20_000)]);
  });

  it('Undo after a burst of taps sends the delay from before the burst', async () => {
    await openDelay();

    part('[data-obs-delay-early]').click();
    await flushPromises();
    part('[data-obs-delay-early]').click();
    await writeOut();

    expect(undos).toHaveLength(1);

    undos[0]?.();
    await writeOut();

    expect(posts).toEqual([delayWrite(60), delayWrite(40)]);
    expect(cached()?.[0]?.syncOffsetMs).toBe(40);
  });

  it('a refused change puts the old delay back, says so and offers no Undo', async () => {
    await openDelay();

    refuse = true;
    part('[data-obs-delay-early]').click();
    await writeOut();

    expect(cached()?.[0]?.syncOffsetMs).toBe(40);
    expect(part('[data-obs-delay="Mic"]').textContent).toContain('40 ms');
    expect(part<HTMLInputElement>('[data-obs-delay-field]').value).toBe('40');
    expect(toasts).toHaveLength(1);
    expect(undos).toHaveLength(0);
  });
});

function savedDelay(sceneName: string, inputName: string, syncOffsetMs: number) {
  return {
    sceneName,
    inputName,
    syncOffsetMs,
  } as const satisfies ObsSceneSoundDelay;
}

async function openSavedDelays(): Promise<void> {
  await openDelay();
  await writeOut();
}

function listedScenes(): (string | undefined)[] {
  const rows = document.body.querySelectorAll<HTMLElement>('[data-obs-scene-delay]');

  return Array.from(rows, (row) => row.dataset.obsSceneDelay);
}

describe('the sound delays saved per scene', () => {
  it('saves the delay on screen for the live scene and lists it', async () => {
    await openSavedDelays();

    part('[data-obs-delay-early]').click();
    await writeOut();
    part('[data-obs-delay-save]').click();
    await writeOut();

    expect(savedDelays).toEqual([savedDelay('Gaming', 'Mic', 50)]);
    expect(part('[data-obs-scene-delay="Gaming"]').textContent).toContain('50 ms');
  });

  it('lists the scenes of this source only, by name', async () => {
    savedDelays = [
      savedDelay('Talking', 'Mic', 80),
      savedDelay('Camera only', 'Desktop audio', 20),
      savedDelay('Gaming', 'Mic', 120),
    ];

    await openSavedDelays();

    expect(listedScenes()).toEqual(['Gaming', 'Talking']);
  });

  it('forgets one scene of this source, and Undo saves the same delay again', async () => {
    const ofDesktop = savedDelay('Gaming', 'Desktop audio', 20);
    const ofMic = savedDelay('Gaming', 'Mic', 120);

    savedDelays = [ofMic, ofDesktop];
    await openSavedDelays();

    part('[data-obs-scene-delay="Gaming"] [data-obs-delay-forget]').click();
    await writeOut();

    expect(savedDelays).toEqual([ofDesktop]);
    expect(listedScenes()).toEqual([]);

    undos[0]?.();
    await writeOut();

    expect(savedDelays).toEqual([ofDesktop, ofMic]);
    expect(listedScenes()).toEqual(['Gaming']);
  });

  it.each([
    ['save', '[data-obs-delay-save]'],
    ['forget', '[data-obs-delay-forget]'],
  ])('a refused %s keeps the saved delay, says so and offers no Undo', async (_action, button) => {
    savedDelays = [savedDelay('Gaming', 'Mic', 120)];
    await openSavedDelays();

    refuse = true;
    part(button).click();
    await writeOut();

    expect(part('[data-obs-scene-delay="Gaming"]').textContent).toContain('120 ms');
    expect(toasts).toHaveLength(1);
    expect(undos).toHaveLength(0);
  });

  it('cannot save while OBS does not say which scene is live', async () => {
    liveScene = null;
    await openSavedDelays();

    expect(part('[data-obs-delay-save]').disabled).toBe(true);
  });
});
