<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The clap test of one OBS input: record a clap, open the recording, point at the picture, set the delay.
// Every step has one primary button, and it does the next thing. Closing never stops OBS: it ends the recording itself.
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import ClapCountdown from './ClapCountdown.vue';
import ClapDriftAdvice from './ClapDriftAdvice.vue';
import ClapDriftNote from './ClapDriftNote.vue';
import ClapPicture from './ClapPicture.vue';
import ClapResult from './ClapResult.vue';
import { fileNameOf } from './readClapFile';
import { useClapTest } from './useClapTest';

const props = defineProps<{ inputName: string }>();

const open = defineModel<boolean>('open', { required: true });

const words = 'dashboard.obs.audio.delay.clap';
const guideSteps = ['computer', 'camera', 'quiet', 'clap'] as const;

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const {
  step,
  problem,
  isAsking,
  recording,
  clip,
  verdict,
  drift,
  waitMinutes,
  delayToSet,
  record,
  openFile,
  judge,
  setDelay,
  stop,
  reset,
} = useClapTest(channelId, () => props.inputName);

const body = useTemplateRef<HTMLElement>('body');
const filePicker = useTemplateRef<HTMLInputElement>('filePicker');
const pictureSeconds = ref<number | null>(null);

const fileName = computed(() => fileNameOf(recording.value?.path ?? ''));
const folder = computed(() => recording.value?.path.slice(0, -fileName.value.length - 1));

const problemText = computed(() => {
  if (!problem.value)
    return null;

  const detail = 'detail' in problem.value
    ? problem.value.detail
    : '';

  return t(`${words}.problem.${problem.value.kind}`, { detail, name: props.inputName });
});

// What the result step shows. Drift goes first: a delay from this clap would be wrong again soon.
const outcome = computed(() =>
  drift.value?.kind === 'drift'
    ? 'drift'
    : verdict.value?.kind);

// A delay that is set, or nothing to do, leaves room for the next question: does the sound stay in place?
const note = computed(() => {
  const hasRoom = outcome.value === 'inSync' || outcome.value === 'change';

  if (!hasRoom || !drift.value || drift.value.kind === 'drift')
    return null;

  if (drift.value.kind === 'steady') {
    return {
      kind: drift.value.kind,
      minutes: drift.value.minutes,
      movedMs: drift.value.movedMs,
    };
  }

  return { kind: drift.value.kind, minutes: drift.value.waitMinutes };
});

const action = computed(() => {
  const named = step.value === 'result'
    ? outcome.value
    : step.value;

  return t(`${words}.${named}.action`, { value: delayToSet.value ?? 0 });
});

const isPrimaryOff = computed(() => {
  if (step.value === 'picture')
    return pictureSeconds.value === null;

  return step.value === 'recording' || step.value === 'reading';
});

const dismiss = computed(() => {
  if (step.value === 'set')
    return 'close';

  const isDone = outcome.value === 'inSync' || outcome.value === 'drift';

  return step.value === 'result' && isDone
    ? 'none'
    : 'cancel';
});

async function followVerdict(): Promise<void> {
  if (delayToSet.value !== null) {
    await setDelay();
  } else if (outcome.value === 'soundTooLate') {
    await record(false);
  } else {
    open.value = false;
  }
}

async function goOn(): Promise<void> {
  switch (step.value) {
    case 'guide':
    case 'set':
      await record(false);
      break;
    case 'askLive':
      await record(true);
      break;
    case 'openFile':
      filePicker.value?.click();
      break;
    case 'picture':
      if (pictureSeconds.value !== null) {
        judge(pictureSeconds.value);
      }

      break;
    case 'result':
      await followVerdict();
      break;
    case 'recording':
    case 'reading':
      break;
  }
}

async function takeFile(): Promise<void> {
  const file = filePicker.value?.files?.[0];

  if (!filePicker.value || !file) return;

  // The browser reports the same file only once, and a person may pick it again.
  filePicker.value.value = '';
  await openFile(file);
}

watch(open, (isOpen) => {
  if (isOpen) {
    reset();
  } else {
    // What is on screen stays while the dialog fades out.
    stop();
  }
});

// The primary goes off during a recording and loses the focus then, so each new step takes it.
watch(step, async () => {
  await nextTick();

  const target = body.value?.querySelector<HTMLElement>('[data-step-focus]') ?? body.value;

  target?.focus();
});
</script>

<template>
  <FormDialog
    v-model:open="open"
    data-clap-test
    class="sm:max-w-160"
    :title="$t(`${words}.title`, { name: inputName })"
    :action="action"
    :pending="isAsking"
    :disabled="isPrimaryOff"
    :dismiss="dismiss"
    @submit="goOn"
  >
    <div ref="body" tabindex="-1" class="flex flex-col gap-4 outline-none" :data-clap-step-name="step">
      <InlineNotice v-if="problemText" tone="error" data-clap-problem>{{ problemText }}</InlineNotice>

      <template v-if="step === 'guide'">
        <p>{{ $t(`${words}.guide.intro`) }}</p>
        <ol class="flex list-decimal flex-col gap-2 pl-5">
          <li v-for="guideStep in guideSteps" :key="guideStep">
            {{ $t(`${words}.guide.${guideStep}`) }}
          </li>
        </ol>
        <ClapDriftNote
          v-if="waitMinutes !== null"
          :kind="waitMinutes > 0 ? 'tooSoon' : 'ready'"
          :minutes="waitMinutes"
        />
      </template>

      <div v-else-if="step === 'askLive'" class="flex flex-col gap-2">
        <p class="text-xl font-semibold">{{ $t(`${words}.askLive.title`) }}</p>
        <p>{{ $t(`${words}.askLive.text`) }}</p>
      </div>

      <ClapCountdown v-else-if="step === 'recording'" />

      <template v-else-if="step === 'openFile'">
        <div class="flex flex-col gap-1">
          <p>{{ $t(`${words}.openFile.title`) }}</p>
          <p data-clap-file class="text-xl font-semibold wrap-anywhere">{{ fileName }}</p>
        </div>
        <div class="flex flex-col gap-1">
          <p>{{ $t(`${words}.openFile.folder`) }}</p>
          <p class="font-medium wrap-anywhere">{{ folder }}</p>
        </div>
        <div class="flex flex-col gap-1 text-muted-foreground">
          <p>{{ $t(`${words}.openFile.hint`) }}</p>
          <p>{{ $t(`${words}.openFile.private`) }}</p>
        </div>
        <!-- A picked file is no typed work, so the dialog does not hear of it and never asks to save it. -->
        <input
          ref="filePicker"
          type="file"
          class="hidden"
          tabindex="-1"
          accept="video/*,.mkv"
          :aria-label="$t(`${words}.openFile.action`)"
          @input.stop
          @change.stop="takeFile"
        >
      </template>

      <p v-else-if="step === 'reading'" role="status">{{ $t(`${words}.reading.text`) }}</p>

      <template v-else-if="step === 'picture' && clip && recording">
        <div class="flex flex-col gap-1">
          <p class="font-semibold">{{ $t(`${words}.picture.title`) }}</p>
          <p>{{ $t(`${words}.picture.text`) }}</p>
        </div>
        <ClapPicture
          v-model:seconds="pictureSeconds"
          :clip="clip"
          :frames-per-second="recording.framesPerSecond"
        />
      </template>

      <ClapDriftAdvice
        v-else-if="step === 'result' && drift?.kind === 'drift' && recording"
        :drift="drift"
        :sample-rate="recording.sampleRate"
      />

      <template v-else-if="step === 'result' && verdict && recording">
        <ClapResult :verdict="verdict" :input-name="inputName" :delay-ms="recording.delayMs" />
        <ClapDriftNote v-if="note" v-bind="note" />
      </template>

      <div v-else-if="step === 'set'" class="flex flex-col gap-2">
        <p class="text-xl font-semibold tabular-nums">
          {{ $t(`${words}.set.title`, { value: delayToSet }) }}
        </p>
        <p>{{ $t(`${words}.set.text`) }}</p>
      </div>
    </div>
  </FormDialog>
</template>
