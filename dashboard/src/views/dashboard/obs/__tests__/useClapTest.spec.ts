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
import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { defineComponent } from 'vue';

import { i18n } from '@/i18n';

import { longestWaitMs } from '../clap/answerWithin';
import { useClapTest } from '../clap/useClapTest';
import { batches, fakeMedia, obs, recordingFile, resetObs } from './clapFakes';
import { clap, noise, record } from './clapSounds';

vi.mock('@/api/client', async () => ({ client: (await import('./clapFakes')).client }));

let mounted: VueWrapper | null = null;

beforeEach(() => {
  resetObs();
  fakeMedia();
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  vi.useRealTimers();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

function start() {
  const made: ReturnType<typeof useClapTest>[] = [];
  const host = defineComponent({
    setup: () => {
      const test = useClapTest('c1', () => 'Mic');

      made.push(test);

      return () => null;
    },
  });
  const queryClient = new QueryClient();

  mounted = mount(host, { global: { plugins: [i18n, [VueQueryPlugin, { queryClient }]] } });

  return made[0]!;
}

const quiet = noise(0.001);
const oneClap = record(quiet, clap(3));
const earlyClap = record(quiet, clap(2.9));

describe('the recording of a clap', () => {
  it('asks OBS for the delay, a recording of six seconds and its stop, in one list', async () => {
    const test = start();

    await test.record(false);

    expect(batches().map((post) => post.body)).toEqual([{
      requests: [
        { requestType: 'GetVideoSettings' },
        { requestType: 'GetInputAudioSyncOffset', requestData: { inputName: 'Mic' } },
        { requestType: 'StartRecord' },
        { requestType: 'Sleep', requestData: { sleepMillis: 6000 } },
        { requestType: 'StopRecord' },
        { requestType: 'Sleep', requestData: { sleepMillis: 1000 } },
        { requestType: 'GetStats' },
        {
          requestType: 'GetProfileParameter',
          requestData: { parameterCategory: 'Audio', parameterName: 'SampleRate' },
        },
      ],
      execution: 0,
      haltOnFailure: true,
    }]);

    expect(test.step.value).toBe('openFile');
  });

  it('sends nothing while OBS is recording, and says so', async () => {
    obs.recording = true;

    const test = start();

    await test.record(true);

    expect(batches()).toEqual([]);
    expect(test.problem.value).toEqual({ kind: 'alreadyRecording' });
  });

  it('records on a live stream only after a yes', async () => {
    obs.streaming = true;

    const test = start();

    await test.record(false);

    expect(test.step.value).toBe('askLive');
    expect(batches()).toEqual([]);

    await test.record(true);

    expect(batches()).toHaveLength(1);
    expect(test.step.value).toBe('openFile');
  });

  it('says that OBS did not answer when the bot cannot reach it', async () => {
    obs.reachable = false;

    const test = start();

    await test.record(false);

    expect(test.problem.value).toEqual({ kind: 'noAnswer' });
    expect(batches()).toEqual([]);
  });

  it('stops waiting when the answer of OBS never comes', async () => {
    vi.useFakeTimers();
    obs.silent = true;

    const test = start();
    const done = test.record(false);

    await vi.advanceTimersByTimeAsync(longestWaitMs);
    await done;

    expect(test.step.value).toBe('guide');
    expect(test.problem.value).toEqual({ kind: 'noAnswer' });
  });
});

describe('the file of the recording', () => {
  async function open(file: File) {
    const test = start();

    await test.record(false);
    await test.openFile(file);

    return test;
  }

  it('refuses a file with another name and waits for the right one', async () => {
    const test = await open(recordingFile(oneClap, 'holiday.mkv'));

    expect(test.step.value).toBe('openFile');
    expect(test.problem.value).toEqual({ kind: 'wrongFile', detail: 'holiday.mkv' });
  });

  it('takes the mp4 that OBS made of the same recording', async () => {
    const test = await open(recordingFile(oneClap, '2026-12-28 14-03-12.mp4'));

    expect(test.step.value).toBe('picture');
  });

  it.each([
    ['mkv', 'openFile', 'unreadable'],
    ['mp4', 'guide', 'unreadableMp4'],
  ])('an %s the browser cannot read leads to step %s', async (extension, step, kind) => {
    const test = await open(new File(['broken'], `2026-12-28 14-03-12.${extension}`));

    expect(test.step.value).toBe(step);
    expect(test.problem.value).toEqual({ kind });
  });

  it.each([
    ['silent', [quiet]],
    ['several', [quiet, clap(2), clap(4)]],
  ])('a recording that is "%s" asks for a new clap', async (kind, sounds) => {
    const samples = record(...sounds);
    const test = await open(recordingFile(samples));

    expect(test.step.value).toBe('guide');
    expect(test.problem.value).toEqual({ kind });
  });
});

describe('the whole test', () => {
  it('sets the delay from the first clap, and the second clap says it is in sync', async () => {
    const test = start();

    await test.record(false);
    await test.openFile(recordingFile(earlyClap));
    test.judge(3);
    await test.setDelay();

    expect(test.step.value).toBe('set');
    expect(obs.delayMs).toBe(140);

    await test.record(false);
    await test.openFile(recordingFile(oneClap));
    test.judge(3);

    expect(test.verdict.value?.kind).toBe('inSync');
    expect(test.delayToSet.value).toBeNull();
  });
});
