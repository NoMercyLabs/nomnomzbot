<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The sound delay of one OBS input: the value in the mixer row and the box that changes it.
// The buttons say what the streamer hears, not a plus or a minus: early sound gets more delay, late sound less.
// A burst of taps goes out as one write, so one Undo puts back the delay from before the burst.
import { useDebounceFn } from '@vueuse/core';
import { computed, ref, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import { useObsSetInputSyncOffset, type ObsInput } from '@/api/obs';
import NumberInput from '@/components/layout/NumberInput.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import {
  ResponsivePopover,
  ResponsivePopoverContent,
  ResponsivePopoverTrigger,
} from '@/components/ui/responsive-popover';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useNumberField } from '@/composables/useNumberField';
import { useUndoOffer } from '@/composables/useUndoOffer';
import Timer from '~icons/nnz/timer';

import { toastObsError } from '../obsToast';
import SceneSoundDelays from './SceneSoundDelays.vue';

const props = defineProps<{ input: ObsInput }>();

// The delays OBS accepts, in milliseconds (ObsSyncOffsetLimits.cs). A positive delay plays the sound later.
const minMs = -950;
const maxMs = 20_000;
const stepMs = 10;
const writeDelayMs = 300;

const { t } = useI18n();
const { channelId } = useCurrentChannel();

const setOffset = useObsSetInputSyncOffset(channelId);
const { offer, withdraw } = useUndoOffer(channelId);
const fieldId = useId();

// The delay the taps have reached before OBS has it.
const pending = ref<number | null>(null);

const stored = computed(() => Number(props.input.syncOffsetMs ?? 0));
const delay = computed(() => pending.value ?? stored.value);
const undoAbout = computed(() => `obs-sound-delay:${props.input.name}`);

function release(sent: number): void {
  if (pending.value === sent) {
    pending.value = null;
  }
}

function putBack(inputName: string, before: number): void {
  pending.value = null;

  // The Undo can outlive this row, and only the promise still reports a refusal then.
  setOffset.mutateAsync({ inputName, syncOffsetMs: before }).catch(toastObsError);
}

const flush = useDebounceFn((): void => {
  const next = pending.value;
  const before = stored.value;
  const inputName = props.input.name;

  if (next === null) return;

  if (next === before) {
    pending.value = null;

    return;
  }

  setOffset.mutate({ inputName, syncOffsetMs: next }, {
    onError: toastObsError,
    onSuccess: () => offer({
      about: undoAbout.value,
      message: t('dashboard.obs.audio.delay.changed', { name: inputName, value: next }),
      undo: () => putBack(inputName, before),
    }),
    onSettled: () => release(next),
  });
}, writeDelayMs);

function change(next: number): void {
  // A new delay is the newer choice, so the Undo of an older one goes away.
  withdraw(undoAbout.value);
  pending.value = Math.min(maxMs, Math.max(minMs, next));
  void flush();
}

const field = useNumberField({
  stored: () => delay.value,
  fewest: minMs,
  most: () => maxMs,
  commit: change,
});
</script>

<template>
  <div class="flex shrink-0 items-center gap-2">
    <span
      v-if="delay !== 0"
      :data-obs-delay="input.name"
      class="text-sm tabular-nums text-muted-foreground"
    >
      {{ $t('dashboard.obs.audio.delay.value', { value: delay }) }}
    </span>
    <ResponsivePopover>
      <ResponsivePopoverTrigger>
        <Button
          variant="ghost"
          size="icon"
          class="[--button-icon:20px]! max-md:[--button-height:44px]!"
          :data-obs-delay-open="input.name"
          :aria-label="$t('dashboard.obs.audio.delay.title', { name: input.name })"
        >
          <Timer class="size-5" />
        </Button>
      </ResponsivePopoverTrigger>
      <ResponsivePopoverContent
        :title="$t('dashboard.obs.audio.delay.title', { name: input.name })"
        align="end"
        class="w-88 p-0"
      >
        <!-- The two buttons come first: a phone sheet focuses its first control, and a field opens the keyboard. -->
        <div class="flex flex-col gap-4 p-4">
          <div class="flex flex-col gap-1">
            <p class="text-sm font-semibold wrap-anywhere">
              {{ $t('dashboard.obs.audio.delay.title', { name: input.name }) }}
            </p>
            <p class="text-sm text-muted-foreground">
              {{ $t('dashboard.obs.audio.delay.help') }}
            </p>
          </div>
          <div class="grid grid-cols-2 gap-2">
            <Button
              variant="outline"
              class="h-auto! min-h-13 flex-col gap-1! px-2!"
              data-obs-delay-early
              :disabled="delay >= maxMs"
              @click="change(delay + stepMs)"
            >
              <span>{{ $t('dashboard.obs.audio.delay.early') }}</span>
              <span class="text-xs font-normal">
                {{ $t('dashboard.obs.audio.delay.later', { step: stepMs }) }}
              </span>
            </Button>
            <Button
              variant="outline"
              class="h-auto! min-h-13 flex-col gap-1! px-2!"
              data-obs-delay-late
              :disabled="delay <= minMs"
              @click="change(delay - stepMs)"
            >
              <span>{{ $t('dashboard.obs.audio.delay.late') }}</span>
              <span class="text-xs font-normal">
                {{ $t('dashboard.obs.audio.delay.sooner', { step: stepMs }) }}
              </span>
            </Button>
          </div>
          <div class="flex items-end gap-2">
            <Field class="min-w-0 flex-1">
              <FieldLabel :for="fieldId">{{ $t('dashboard.obs.audio.delay.field') }}</FieldLabel>
              <NumberInput
                :id="fieldId"
                v-model="field.text.value"
                as-text
                optional
                class="tabular-nums max-md:h-11!"
                data-obs-delay-field
                :min="minMs"
                :max="maxMs"
                @blur="field.save"
                @keydown.enter="field.save"
              />
            </Field>
            <Button
              variant="outline"
              class="max-md:[--button-height:44px]!"
              data-obs-delay-reset
              :disabled-reason="delay === 0 ? $t('common.off.atDefaults') : undefined"
              @click="change(0)"
            >
              {{ $t('dashboard.obs.audio.delay.reset') }}
            </Button>
          </div>
          <SceneSoundDelays :input-name="input.name" :delay-ms="delay" />
        </div>
      </ResponsivePopoverContent>
    </ResponsivePopover>
  </div>
</template>
