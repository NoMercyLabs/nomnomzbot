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

import { vi } from 'vitest';

import type { components } from '@/api/schema';

type ObsRequest = components['schemas']['ObsRequest'];
type ObsResponse = components['schemas']['ObsResponse'];

export type Post = {
  path: string;
  body: { requests?: readonly ObsRequest[]; syncOffsetMs?: number };
};

export const recordingPath = 'C:/Users/crumb/Videos/2026-12-28 14-03-12.mkv';

// OBS as the bot reaches it. `silent` leaves every batch without an answer.
export const obs = {
  streaming: false,
  recording: false,
  reachable: true,
  silent: false,
  delayMs: 40,
  // Two hours of pictures at 60 a second.
  frames: 432_000,
  sampleRate: '48000' as string | null,
  posts: [] as Post[],
};

export function resetObs(): void {
  localStorage.clear();

  Object.assign(obs, {
    frames: 432_000,
    sampleRate: '48000',
    streaming: false,
    recording: false,
    reachable: true,
    silent: false,
    delayMs: 40,
    posts: [],
  });
}

const refused = 'A recording is already running.';

function answerTo(requestType: string): ObsResponse {
  const answers: Record<string, ObsResponse> = {
    GetVideoSettings: { ok: true, responseData: { fpsNumerator: 60, fpsDenominator: 1 } },
    GetInputAudioSyncOffset: { ok: true, responseData: { inputAudioSyncOffset: obs.delayMs } },
    StartRecord: { ok: !obs.recording, error: obs.recording
      ? refused
      : null },
    StopRecord: { ok: true, responseData: { outputPath: recordingPath } },
    GetStats: { ok: true, responseData: { renderTotalFrames: obs.frames } },
    GetProfileParameter: { ok: true, responseData: { parameterValue: obs.sampleRate } },
  };

  return answers[requestType] ?? { ok: true };
}

// OBS halts a batch at the first refusal, and the answers end there.
function answerBatch(requests: readonly ObsRequest[]): ObsResponse[] {
  const answers = requests.map((request) => answerTo(request.requestType));
  const failure = answers.findIndex((answer) => !answer.ok);

  return failure === -1
    ? answers
    : answers.slice(0, failure + 1);
}

const ok = { status: 200, ok: true };
const unreachable = { error: { detail: 'OBS is not connected' }, response: { status: 503, ok: false } };

function answerRead(path: string) {
  if (path.endsWith('/obs/scene-sound-delays'))
    return [];

  return {
    currentScene: 'Talking',
    streaming: obs.streaming,
    recording: obs.recording,
    recordPaused: false,
    replayBufferActive: false,
  };
}

export const client = {
  use: () => undefined,
  GET: async (path: string) =>
    obs.reachable
      ? { data: { data: answerRead(path) }, response: ok }
      : unreachable,
  POST: async (path: string, { body }: Pick<Post, 'body'>) => {
    obs.posts.push({ path, body });

    if (obs.silent)
      return new Promise<never>(() => {});

    if (body.requests)
      return { data: { data: answerBatch(body.requests) }, response: ok };

    obs.delayMs = body.syncOffsetMs ?? obs.delayMs;

    return { data: { data: {} }, response: ok };
  },
};

export function batches(): Post[] {
  return obs.posts.filter((post) => post.path.endsWith('/obs/request/batch'));
}

// A recording is a file with the bare samples in it. Any other content is a file the browser cannot read.
export function recordingFile(samples: Float32Array<ArrayBuffer>, name = '2026-12-28 14-03-12.mkv') {
  return new File([samples.buffer], name);
}

// jsdom plays no media, so these stand in for the decoder and the video of the browser.
export function fakeMedia(): void {
  vi.stubGlobal('OfflineAudioContext', class {
    async decodeAudioData(bytes: ArrayBuffer) {
      const samples = new Float32Array(bytes);

      return {
        numberOfChannels: 1,
        length: samples.length,
        getChannelData: () => samples,
      };
    }
  });

  vi.stubGlobal('URL', Object.assign(URL, {
    createObjectURL: () => 'blob:clap',
    revokeObjectURL: vi.fn<(url: string) => void>(),
  }));

  vi.spyOn(HTMLVideoElement.prototype, 'videoWidth', 'get').mockReturnValue(1920);

  vi.spyOn(HTMLMediaElement.prototype, 'duration', 'get').mockReturnValue(6);

  vi.spyOn(HTMLMediaElement.prototype, 'src', 'set').mockImplementation(function (this: HTMLMediaElement) {
    queueMicrotask(() => {
      this.dispatchEvent(new Event('loadedmetadata'));
      this.dispatchEvent(new Event('loadeddata'));
    });
  });

  vi.spyOn(HTMLMediaElement.prototype, 'currentTime', 'set').mockImplementation(function (this: HTMLMediaElement) {
    queueMicrotask(() => this.dispatchEvent(new Event('seeked')));
  });
}
