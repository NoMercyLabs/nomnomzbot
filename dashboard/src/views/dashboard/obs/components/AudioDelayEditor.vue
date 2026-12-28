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

import type { ObsInput } from '@/api/obs';
import NumberInput from '@/components/layout/NumberInput.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import {
  ResponsivePopover,
  ResponsivePopoverContent,
  ResponsivePopoverTrigger,
} from '@/components/ui/responsive-popover';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useNumberField } from '@/composables/useNumberField';
import Timer from '~icons/nnz/timer';

import ClapTestDialog from '../clap/ClapTestDialog.vue';
import { soundDelayLimits } from '../clap/clapVerdict';
import { useSoundDelayWrite } from '../useSoundDelayWrite';
import SceneSoundDelays from './SceneSoundDelays.vue';

const props = defineProps<{ input: ObsInput }>();

const { minMs, maxMs } = soundDelayLimits;
const stepMs = 10;
const writeDelayMs = 300;

const { channelId } = useCurrentChannel();
const { write, withdrawUndo } = useSoundDelayWrite(channelId);
const { can } = useCan();
const fieldId = useId();

const isOpen = ref(false);
const isClapTestOpen = ref(false);

// The clap test starts a recording in OBS.
const canRecord = computed(() => can('obs:control:broadcast'));

function openClapTest(): void {
  isOpen.value = false;
  isClapTestOpen.value = true;
}

// The delay the taps have reached before OBS has it.
const pending = ref<number | null>(null);

const stored = computed(() => Number(props.input.syncOffsetMs ?? 0));
const delay = computed(() => pending.value ?? stored.value);

const flush = useDebounceFn(async (): Promise<void> => {
  const next = pending.value;
  const before = stored.value;

  if (next === null) return;

  if (next !== before) {
    await write({
      inputName: props.input.name,
      before,
      next,
    });
  }

  // A tap during the write is a newer delay, and that one still has to go out.
  if (pending.value === next) {
    pending.value = null;
  }
}, writeDelayMs);

function change(next: number): void {
  // A new delay is the newer choice, so the Undo of an older one goes away.
  withdrawUndo(props.input.name);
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
    <ResponsivePopover v-model:open="isOpen">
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
          <!-- On a phone an off button shows its reason under itself, and that needs the whole width. -->
          <div class="flex items-end gap-2 max-md:flex-col max-md:items-stretch">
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
          <Button
            v-if="canRecord"
            variant="outline"
            class="max-md:[--button-height:44px]!"
            data-obs-delay-clap
            :disabled-reason="input.muted === true
              ? $t('dashboard.obs.audio.delay.clap.muted', { name: input.name })
              : undefined"
            @click="openClapTest"
          >
            {{ $t('dashboard.obs.audio.delay.clap.open') }}
          </Button>
          <SceneSoundDelays :input-name="input.name" :delay-ms="delay" />
        </div>
      </ResponsivePopoverContent>
    </ResponsivePopover>
    <ClapTestDialog v-if="canRecord" v-model:open="isClapTestOpen" :input-name="input.name" />
  </div>
</template>
