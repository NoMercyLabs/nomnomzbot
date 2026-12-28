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

import { useMutation, useQueryClient } from '@tanstack/vue-query';
import { toValue, type MaybeRefOrGetter } from 'vue';

import { failed } from './channelQuery';
import { client } from './client';
import { obsStateKey } from './obs';
import type { components } from './schema';

type ObsResponse = components['schemas']['ObsResponse'];

export type ClapRecording = {
  path: string;
  framesPerSecond: number;
  // The delay the source had while OBS recorded.
  delayMs: number;
  // When OBS answered, in milliseconds since 1970.
  at: number;
  // The pictures OBS had made by then since it started, and its sample rate in Hz. Null when OBS did not say.
  obsFrames: number | null;
  sampleRate: number | null;
};

export type ClapRecordingAnswer =
  | { saved: true; recording: ClapRecording } |
  {
    saved: false;
    started: boolean;
    reason: string | null;
  };

const version = '1';

// The bot waits 10 seconds for an answer of OBS, so the recording stays well under that.
export const clapRecordingMs = 6000;

// OBS does the whole list by itself, so it stops the recording even when this page is closed by then. It halts at
// the first refusal: StartRecord refuses while a recording runs, and the StopRecord after it then never comes.
function clapRequests(inputName: string) {
  return [
    { requestType: 'GetVideoSettings' },
    { requestType: 'GetInputAudioSyncOffset', requestData: { inputName } },
    { requestType: 'StartRecord' },
    { requestType: 'Sleep', requestData: { sleepMillis: clapRecordingMs } },
    { requestType: 'StopRecord' },
    // OBS answers before it has stopped, and refuses a new recording until then (about a second, measured).
    { requestType: 'Sleep', requestData: { sleepMillis: 1000 } },
    // After the recording, so a refusal of these two never costs the recording.
    { requestType: 'GetStats' },
    {
      requestType: 'GetProfileParameter',
      requestData: { parameterCategory: 'Audio', parameterName: 'SampleRate' },
    },
  ];
}

// A count of OBS that is not there, or zero, is no answer.
function countOrNull(response: ObsResponse | undefined, field: string): number | null {
  const count = Number(response?.responseData?.[field]);

  return count > 0
    ? count
    : null;
}

function readAnswer(responses: readonly ObsResponse[]) {
  const [video, delay, start, , stop, , stats, sampleRate] = responses;
  const path = stop?.responseData?.outputPath;
  const frames = Number(video?.responseData?.fpsNumerator);
  const framesPerSecond = frames / Number(video?.responseData?.fpsDenominator);
  const delayMs = Number(delay?.responseData?.inputAudioSyncOffset);

  if (stop?.ok && typeof path === 'string' && framesPerSecond > 0 && Number.isFinite(delayMs)) {
    return {
      saved: true,
      recording: {
        path,
        framesPerSecond,
        delayMs,
        at: Date.now(),
        obsFrames: countOrNull(stats, 'renderTotalFrames'),
        sampleRate: countOrNull(sampleRate, 'parameterValue'),
      },
    } as const satisfies ClapRecordingAnswer;
  }

  return {
    saved: false,
    started: start?.ok === true,
    reason: responses.find((response) => !response.ok)?.error ?? null,
  } as const satisfies ClapRecordingAnswer;
}

// Records a few seconds in OBS for the clap test and answers which file OBS wrote.
export function useObsClapRecording(channelId: MaybeRefOrGetter<string | null>) {
  const queries = useQueryClient();

  return useMutation({
    mutationFn: async (inputName: string): Promise<ClapRecordingAnswer> => {
      const { data, error, response } = await client.POST(
        '/api/v{version}/channels/{channelId}/obs/request/batch',
        {
          params: { path: { version, channelId: toValue(channelId) as string } },
          body: {
            requests: clapRequests(inputName),
            // ObsBatchExecution.SerialRealtime: one after the other, the only kind that can wait in milliseconds.
            execution: 0,
            haltOnFailure: true,
          },
        },
      );

      if (error !== undefined)
        throw failed('obs output', response.status, error);

      return readAnswer(data?.data ?? []);
    },
    onSettled: () => queries.invalidateQueries({ queryKey: obsStateKey(toValue(channelId)) }),
  });
}
