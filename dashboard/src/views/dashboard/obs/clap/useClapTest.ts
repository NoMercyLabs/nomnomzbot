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

import { computed, onScopeDispose, readonly, ref, shallowRef, type MaybeRefOrGetter } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import { useObsState } from '@/api/obs';
import {
  useObsClapRecording,
  type ClapRecording,
  type ClapRecordingAnswer,
} from '@/api/obsClapRecording';
import { claimError, errorText } from '@/lib/errors';

import { useSoundDelayWrite } from '../useSoundDelayWrite';
import { answerWithin } from './answerWithin';
import { compareClaps, minutesToWait, type DriftAnswer } from './clapDrift';
import { clapVerdict, type ClapVerdict } from './clapVerdict';
import {
  isRecordingAt,
  readClapFile,
  type ClapClip,
  type ClapFileAnswer,
  type ClapFileProblem,
} from './readClapFile';
import { useClapMark } from './useClapMark';

export type ClapStep =
  | 'guide' |
  'askLive' |
  'recording' |
  'openFile' |
  'reading' |
  'picture' |
  'result' |
  'set';

export type ClapProblem =
  | { kind: 'noAnswer' | 'alreadyRecording' | 'notSaved' | ClapFileProblem } |
  // detail: the name of the file that was picked, or why nothing was recorded.
  { kind: 'wrongFile' | 'refused'; detail: string };

const noAnswer = { kind: 'noAnswer' } as const satisfies ClapProblem;

type Translate = (key: string) => string;

function problemOfError(error: Error, translate: Translate) {
  // The bot answers 503 when OBS cannot be reached or stays silent. The dialog has better words for it than a toast.
  if (error instanceof ApiError && error.status === 503) {
    claimError(error);

    return noAnswer;
  }

  return { kind: 'refused', detail: errorText(error, translate) } as const satisfies ClapProblem;
}

function problemOfAnswer(answer: Exclude<ClapRecordingAnswer, { saved: true }>) {
  if (answer.started)
    return { kind: 'notSaved' } as const satisfies ClapProblem;

  return answer.reason === null
    ? noAnswer
    : { kind: 'refused', detail: answer.reason } as const satisfies ClapProblem;
}

// The steps of the clap test for one input of OBS: record, open the file, point at the picture, set the delay.
// A failed step goes back to the last one the person can repeat and says why in `problem`.
export function useClapTest(channelId: MaybeRefOrGetter<string | null>, inputName: () => string) {
  const { t } = useI18n();
  // Asked only right before a recording, so the answer is never an old one.
  const obs = useObsState(channelId, false);
  const recorder = useObsClapRecording(channelId);
  const { write } = useSoundDelayWrite(channelId);

  const step = ref<ClapStep>('guide');
  const problem = ref<ClapProblem | null>(null);
  const isAsking = ref(false);
  const recording = shallowRef<ClapRecording | null>(null);
  const clip = shallowRef<ClapClip | null>(null);
  const verdict = shallowRef<ClapVerdict | null>(null);
  const drift = shallowRef<DriftAnswer | null>(null);
  const mark = useClapMark(channelId, inputName);

  // Counts the attempts, so an answer that comes after the person closed the test or started again changes nothing.
  let attempt = 0;

  // Read when the test opens. Null: there is no earlier clap to compare with.
  const waitMinutes = ref<number | null>(null);

  const delayToSet = computed(() => {
    // No delay repairs sound that keeps moving.
    if (drift.value?.kind === 'drift')
      return null;

    if (verdict.value?.kind === 'change')
      return verdict.value.delayMs;

    // The sound is far too early even with the longest delay, so the measurement starts over from zero.
    return verdict.value?.kind === 'soundTooEarly'
      ? 0
      : null;
  });

  function startAttempt(): number {
    attempt += 1;
    problem.value = null;

    return attempt;
  }

  function goTo(next: ClapStep, why: ClapProblem | null = null): void {
    isAsking.value = false;
    step.value = next;
    problem.value = why;
  }

  function letGoOfClip(): void {
    if (clip.value) {
      URL.revokeObjectURL(clip.value.url);
      clip.value = null;
    }
  }

  async function recordClap(mine: number): Promise<void> {
    goTo('recording');

    const sent = recorder.mutateAsync(inputName()).catch((error: Error) => error);
    const answer = await answerWithin(sent);

    if (mine !== attempt) return;

    if (answer === null) {
      goTo('guide', noAnswer);
    } else if (answer instanceof Error) {
      goTo('guide', problemOfError(answer, t));
    } else if (answer.saved) {
      recording.value = answer.recording;
      goTo('openFile');
    } else {
      goTo('guide', problemOfAnswer(answer));
    }
  }

  // Records a clap, but never while a recording runs, and on a live stream only after the person said yes.
  async function record(mayRecordLive: boolean): Promise<void> {
    const mine = startAttempt();

    isAsking.value = true;

    const answer = await answerWithin(obs.refetch());

    if (mine !== attempt) return;

    if (answer?.error) {
      goTo('guide', problemOfError(answer.error, t));
    } else if (!answer?.data) {
      goTo('guide', noAnswer);
    } else if (answer.data.recording) {
      goTo('guide', { kind: 'alreadyRecording' });
    } else if (answer.data.streaming && !mayRecordLive) {
      goTo('askLive');
    } else {
      await recordClap(mine);
    }
  }

  function takeFile(answer: ClapFileAnswer): void {
    if ('clip' in answer) {
      clip.value = answer.clip;
      goTo('picture');

      return;
    }

    // Another copy of the same recording can help here; every other problem needs a new clap.
    goTo(answer.problem === 'unreadable'
      ? 'openFile'
      : 'guide', { kind: answer.problem });
  }

  async function openFile(file: File): Promise<void> {
    const mine = startAttempt();

    if (recording.value === null || !isRecordingAt(recording.value.path, file.name)) {
      goTo('openFile', { kind: 'wrongFile', detail: file.name });

      return;
    }

    letGoOfClip();
    goTo('reading');

    const answer = await readClapFile(file);

    if (mine === attempt) {
      takeFile(answer);
    } else if ('clip' in answer) {
      URL.revokeObjectURL(answer.clip.url);
    }
  }

  // Compares this clap with the earlier one of the same source, and keeps the one the next clap is compared with.
  function compareWithEarlier({ obsFrames, ...recorded }: ClapRecording, found: ClapVerdict): void {
    drift.value = obsFrames === null
      ? null
      : compareClaps(mark.value, {
          at: recorded.at,
          lateMs: found.lateMs,
          delayMs: recorded.delayMs,
          framesPerSecond: recorded.framesPerSecond,
          obsFrames,
        });

    // The person is told to delay the camera then, and no clap from before that says anything after it.
    const isPictureToMove = drift.value?.kind !== 'drift' && found.kind === 'soundTooLate';

    mark.value = isPictureToMove
      ? null
      : drift.value?.start ?? null;
  }

  function judge(pictureSeconds: number): void {
    if (recording.value === null || clip.value === null) return;

    const found = clapVerdict({
      soundSeconds: clip.value.clapSeconds,
      pictureSeconds,
      framesPerSecond: recording.value.framesPerSecond,
      delayMs: recording.value.delayMs,
    });

    verdict.value = found;
    compareWithEarlier(recording.value, found);
    goTo('result');
  }

  async function setDelay(): Promise<void> {
    if (recording.value === null || delayToSet.value === null) return;

    const mine = startAttempt();

    isAsking.value = true;

    const isTaken = await answerWithin(write({
      inputName: inputName(),
      before: recording.value.delayMs,
      next: delayToSet.value,
    }));

    if (mine !== attempt) return;

    if (isTaken === null) {
      goTo('result', noAnswer);

      return;
    }

    // A refusal already shows as a toast, and the same button tries again.
    goTo(isTaken
      ? 'set'
      : 'result');
  }

  // Leaves what is on screen, and lets no late answer change it.
  function stop(): void {
    attempt += 1;
    isAsking.value = false;
  }

  function reset(): void {
    stop();
    letGoOfClip();
    recording.value = null;
    verdict.value = null;
    drift.value = null;
    waitMinutes.value = mark.value && minutesToWait(mark.value, Date.now());
    goTo('guide');
  }

  onScopeDispose(() => {
    stop();
    letGoOfClip();
  });

  return {
    step: readonly(step),
    problem: readonly(problem),
    isAsking: readonly(isAsking),
    recording,
    clip,
    verdict,
    drift,
    waitMinutes: readonly(waitMinutes),
    delayToSet,
    record,
    openFile,
    judge,
    setDelay,
    stop,
    reset,
  };
}
