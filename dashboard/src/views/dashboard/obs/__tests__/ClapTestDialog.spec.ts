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

import ClapCountdown from '../clap/ClapCountdown.vue';
import ClapPicture from '../clap/ClapPicture.vue';
import AudioDelayEditor from '../components/AudioDelayEditor.vue';
import en from '../i18n/en.json';
import { batches, fakeMedia, obs, recordingFile, resetObs } from './clapFakes';
import { clap, noise, record } from './clapSounds';

const held = vi.hoisted(() => ({ keys: [] as string[] }));

vi.mock('@/api/client', async () => ({ client: (await import('./clapFakes')).client }));

vi.mock('@/api/access', () => ({
  useChannelAccess: () => ({
    known: ref(true),
    can: (key: string) => held.keys.includes(key),
  }),
}));

vi.mock('@/composables/useCurrentChannel', () => ({
  useCurrentChannel: () => ({ channelId: ref('c1') }),
}));

const words = en.dashboard.obs.audio.delay.clap;
const quiet = noise(0.001);

function clapAt(seconds: number) {
  const sound = clap(seconds);

  return record(quiet, sound);
}

let mounted: VueWrapper | null = null;

beforeEach(() => {
  resetObs();
  fakeMedia();
  held.keys = ['obs:control', 'obs:control:broadcast'];
  i18n.global.mergeLocaleMessage('en', en);

  vi.stubGlobal('ResizeObserver', class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  });
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

function find<T extends Element = HTMLButtonElement>(selector: string): T {
  const found = document.body.querySelector<T>(selector);

  if (!found)
    throw new Error(`Nothing on the page matches ${selector}`);

  return found;
}

function isShown(selector: string): boolean {
  return document.body.querySelector(selector) !== null;
}

async function press(selector: string): Promise<void> {
  find(selector).click();
  await flushPromises();
}

function isOnStep(name: string): Promise<void> {
  return vi.waitFor(() => {
    find(`[data-clap-step-name="${name}"]`);
  });
}

async function openDelay(muted = false): Promise<void> {
  const queryClient = new QueryClient();

  mounted = mount(AudioDelayEditor, {
    attachTo: document.body,
    props: {
      input: {
        name: 'Mic',
        kind: 'wasapi_input_capture',
        muted,
        volumeDb: -6,
        syncOffsetMs: 40,
      },
    },
    global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] },
  });

  await press('[data-obs-delay-open]');
  await vi.waitFor(() => find('[data-obs-delay-reset]'));
}

async function openTest(): Promise<void> {
  await openDelay();
  await press('[data-obs-delay-clap]');
  await isOnStep('guide');
}

async function pick(file: File): Promise<void> {
  const picker = find<HTMLInputElement>('[data-clap-test] input[type="file"]');

  Object.defineProperty(picker, 'files', { value: [file], configurable: true });
  picker.dispatchEvent(new Event('change', { bubbles: true }));
  await flushPromises();
}

function pictureOnScreen(): number {
  const text = find('[data-clap-picture]').textContent ?? '';

  return Number(text.replace(/\D/gu, ''));
}

// Records, opens the recording and says that the hands touch at 3 seconds: picture 180 of a video with 60 a second.
async function clapAndPoint(samples: Float32Array<ArrayBuffer>): Promise<void> {
  await press('[data-form-action]');
  await isOnStep('openFile');
  await pick(recordingFile(samples));
  await isOnStep('picture');
  await vi.waitFor(() => find('[data-form-action]:not(:disabled)'));

  const distance = 180 - pictureOnScreen();

  for (let index = 0; index < Math.abs(distance); index++) {
    await press(`[data-clap-step="${Math.sign(distance)}"]`);
  }

  await press('[data-form-action]');
  await isOnStep('result');
}

describe('the way into the clap test', () => {
  it('closes the delay box and opens the test', async () => {
    await openTest();

    expect(isShown('[data-obs-delay-reset]')).toBe(false);
    expect(find('[role="dialog"]').textContent).toContain('Clap test for Mic');
    expect(obs.posts).toEqual([]);
  });

  // A control a person can never use is not shown to them (Stoney 2026-11-18).
  it('is not there without the right to record', async () => {
    held.keys = ['obs:control'];
    await openDelay();

    expect(isShown('[data-obs-delay-clap]')).toBe(false);
  });

  it('is off while the input is muted', async () => {
    await openDelay(true);

    expect(find('[data-obs-delay-clap]').disabled).toBe(true);
  });
});

describe('the clap test by its buttons', () => {
  it('sets the delay after the first clap and says "in sync" after the second', async () => {
    await openTest();
    await clapAndPoint(clapAt(2.9));

    expect(find('[data-clap-verdict]').textContent).toContain('The sound is 100 ms too early');
    expect(find('[data-form-action]').textContent?.trim()).toBe('Set the delay to 140 ms');

    await press('[data-form-action]');
    await isOnStep('set');

    expect(obs.delayMs).toBe(140);
    expect(find('[data-form-cancel]').textContent?.trim()).toBe('Close');

    await clapAndPoint(clapAt(3));

    expect(find('[data-clap-verdict]').textContent).toContain(words.result.inSync);
    expect(isShown('[data-form-cancel]')).toBe(false);

    await press('[data-form-action]');
    await vi.waitFor(() => expect(isShown('[data-clap-test]')).toBe(false));

    expect(obs.delayMs).toBe(140);
  });

  it('records on a live stream only after "Yes, record now"', async () => {
    obs.streaming = true;
    await openTest();
    await press('[data-form-action]');
    await isOnStep('askLive');

    expect(find('[data-form-action]').textContent?.trim()).toBe(words.askLive.action);
    expect(batches()).toEqual([]);

    await press('[data-form-action]');
    await isOnStep('openFile');

    expect(batches()).toHaveLength(1);
  });

  it('names the wrong file, and takes the right one after it', async () => {
    const samples = clapAt(3);

    await openTest();
    await press('[data-form-action]');
    await isOnStep('openFile');

    expect(find('[data-clap-file]').textContent).toBe('2026-12-28 14-03-12.mkv');

    await pick(recordingFile(samples, 'holiday.mkv'));

    expect(find('[data-clap-problem]').textContent).toContain('You picked holiday.mkv.');

    await pick(recordingFile(samples));
    await isOnStep('picture');

    expect(isShown('[data-clap-problem]')).toBe(false);
  });

  it('can be closed during the recording, and starts at the beginning after that', async () => {
    obs.silent = true;
    await openTest();
    await press('[data-form-action]');
    await isOnStep('recording');

    expect(find('[data-form-action]').disabled).toBe(true);

    await press('[data-form-close]');
    await vi.waitFor(() => expect(isShown('[data-clap-test]')).toBe(false));
    await press('[data-obs-delay-open]');
    await vi.waitFor(() => find('[data-obs-delay-clap]'));
    await press('[data-obs-delay-clap]');
    await isOnStep('guide');

    expect(isShown('[data-clap-problem]')).toBe(false);
    expect(find('[data-form-action]').disabled).toBe(false);
  });
});

describe('a second clap test after some time', () => {
  // The clap of a while ago, with the sound on the picture and a delay of 40 ms.
  function keepEarlierClap(minutesAgo: number): void {
    const mark = {
      at: Date.now() - minutesAgo * 60_000,
      lateMs: 0,
      delayMs: 40,
      framesPerSecond: 60,
      obsFrames: 1000,
    };

    localStorage.setItem('nnz.obs.claps', JSON.stringify({ 'c1:Mic': mark }));
  }

  function keptLateness(): number | undefined {
    const kept: Record<string, { lateMs: number }> = JSON.parse(localStorage.getItem('nnz.obs.claps') ?? '{}');

    return kept['c1:Mic']?.lateMs;
  }

  function noteText(kind: string): string {
    return find(`[data-clap-drift="${kind}"]`).textContent ?? '';
  }

  it('asks for a clap in 30 minutes after the first one, and remembers it', async () => {
    await openTest();

    expect(isShown('[data-clap-drift]')).toBe(false);

    await clapAndPoint(clapAt(3));

    expect(noteText('first')).toContain('clap again in 30 min');
    expect(keptLateness()).toBe(0);
  });

  it('says before the recording how long to wait, or that it is time', async () => {
    keepEarlierClap(10);
    await openTest();

    expect(noteText('tooSoon')).toContain('clap again in 20 min');

    mounted?.unmount();
    document.body.innerHTML = '';
    keepEarlierClap(60);
    await openTest();

    expect(noteText('ready')).toBe(words.drift.note.ready);
  });

  it('says that the sound is steady', async () => {
    keepEarlierClap(60);
    await openTest();
    await clapAndPoint(clapAt(3));

    expect(noteText('steady')).toContain('The sound is steady. It moved 0 ms in 1 hr');
  });

  it('starts over after a restart of OBS', async () => {
    keepEarlierClap(60);
    obs.frames = 60 * 600;
    await openTest();
    await clapAndPoint(clapAt(3.3));

    expect(noteText('restarted')).toContain('Clap again in 30 min');
  });

  it('names a drift with its causes in order, and never offers a delay for it', async () => {
    keepEarlierClap(60);
    await openTest();
    await clapAndPoint(clapAt(3.3));

    const causes = [...document.body.querySelectorAll('[data-clap-cause]')];

    expect(noteText('drift')).toContain('The sound drifts 300 ms per hour');
    expect(noteText('drift')).toContain('It comes later and later');
    expect(causes.map((cause) => cause.getAttribute('data-clap-cause'))).toEqual(['rate', 'program', 'buffering']);
    expect(causes[0]?.textContent).toContain('Sample Rate is 48 kHz now.');
    expect(find('[data-form-action]').textContent?.trim()).toBe(words.drift.action);

    await press('[data-form-action]');
    await vi.waitFor(() => expect(isShown('[data-clap-test]')).toBe(false));

    expect(obs.delayMs).toBe(40);
  });

  it('names no sample rate when OBS gives none', async () => {
    keepEarlierClap(60);
    obs.sampleRate = null;
    await openTest();
    await clapAndPoint(clapAt(2.7));

    expect(noteText('drift')).toContain('It comes earlier and earlier');
    expect(find('[data-clap-cause="rate"]').textContent).toContain(words.drift.rate.windowsUnknown);
    expect(noteText('drift')).not.toContain('Hz');
  });
});

describe('the countdown', () => {
  it('says get ready, then to clap after 2 seconds, then that OBS saves after 5', async () => {
    vi.useFakeTimers();

    const countdown = mount(ClapCountdown, { global: { plugins: [i18n] } });

    mounted = countdown;

    expect(countdown.text()).toBe(words.recording.ready);

    await vi.advanceTimersByTimeAsync(2000);

    expect(countdown.text()).toBe(words.recording.clap);

    await vi.advanceTimersByTimeAsync(3000);

    expect(countdown.text()).toBe(words.recording.saving);
  });
});

describe('the pictures of the recording', () => {
  // jsdom has no such function, so the one a test adds has to go again.
  afterEach(() => {
    Reflect.deleteProperty(HTMLVideoElement.prototype, 'requestVideoFrameCallback');
  });

  async function showPictures(clapSeconds: number) {
    const pictures = mount(ClapPicture, {
      props: {
        clip: { url: 'blob:clap', clapSeconds },
        framesPerSecond: 60,
        seconds: null,
      },
      global: { plugins: [i18n] },
    });

    mounted = pictures;
    await flushPromises();

    return pictures;
  }

  it('steps 1 with an arrow key and 10 with Shift, and stops at the first picture', async () => {
    const pictures = await showPictures(0.21);

    expect(pictures.emitted('update:seconds')?.at(-1)).toEqual([12 / 60]);

    await pictures.trigger('keydown', { key: 'ArrowRight' });

    expect(pictures.emitted('update:seconds')?.at(-1)).toEqual([13 / 60]);

    await pictures.trigger('keydown', { key: 'ArrowLeft', shiftKey: true });

    expect(pictures.emitted('update:seconds')?.at(-1)).toEqual([3 / 60]);

    await pictures.trigger('keydown', { key: 'ArrowLeft', shiftKey: true });

    expect(pictures.emitted('update:seconds')?.at(-1)).toEqual([0]);
    expect(pictures.get('[data-clap-step="-1"]').attributes('disabled')).toBeDefined();
  });

  it('takes the time of the picture itself where the browser reports it', async () => {
    const reports: VideoFrameRequestCallback[] = [];

    Object.defineProperty(HTMLVideoElement.prototype, 'requestVideoFrameCallback', {
      configurable: true,
      value: (report: VideoFrameRequestCallback) => reports.push(report),
    });

    const pictures = await showPictures(3);

    reports[0]?.(0, {
      mediaTime: 2.983,
      presentationTime: 0,
      expectedDisplayTime: 0,
      presentedFrames: 1,
      width: 1920,
      height: 1080,
    });

    expect(pictures.emitted('update:seconds')?.at(-1)).toEqual([2.983]);
  });
});
