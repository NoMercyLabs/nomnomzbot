<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A setting that holds a number: title and help on the left, a number input on the right. The default sits
// beside the title (hint); once the value differs from it, a reset button puts the default back. A refusal
// from the bot shows under the row and marks the input invalid.
import { ref, useId } from 'vue';

import ArrowCounterClockwise from '~icons/nnz/arrow-counter-clockwise';

import { FieldError } from '@/components/ui/field';
import { useTouchedField } from '@/composables/useTouched';

import IconAction from './IconAction.vue';
import NumberInput from './NumberInput.vue';
import RowText from './RowText.vue';

const props = withDefaults(
  defineProps<{
    title: string;
    description?: string;
    hint?: string;
    defaultValue?: number;
    error?: string;
    step?: number;
    min?: number;
    max?: number;
  }>(),
  {
    description: undefined,
    hint: undefined,
    defaultValue: undefined,
    error: undefined,
    step: 1,
    min: undefined,
    max: undefined,
  },
);

const value = defineModel<number>({ default: 0 });
const titleId = useId();

// A number outside the range shows its rule after the person leaves the box; a refusal from the bot shows at once.
const root = ref<HTMLElement | null>(null);
const { shown, errorId, leave } = useTouchedField(root, () => undefined, () => props.error);
</script>

<template>
  <div
    ref="root"
    data-slot="number-row"
    class="min-h-(--row-h) rounded-(--row-radius) px-(--row-pad-x) py-(--row-pad-y)"
    @focusout="leave"
  >
    <!-- The input drops under the text before the text gets narrower than a word or two (basis-24). -->
    <div class="flex flex-wrap items-center gap-x-3 gap-y-1.5">
      <span class="min-w-0 flex-1 basis-24">
        <RowText :title="title" :title-id="titleId" :description="description" :hint="hint" />
      </span>
      <span class="ml-auto flex items-center gap-3">
        <IconAction
          v-if="defaultValue !== undefined && value !== defaultValue"
          data-action="reset-field"
          :label="$t('common.resetField')"
          @click="value = defaultValue"
        >
          <ArrowCounterClockwise class="size-5" />
        </IconAction>
        <NumberInput
          v-model="value"
          class="flex-none text-end"
          :class="max !== undefined && max < 100 ? 'w-20' : 'w-28'"
          :step="step"
          :min="min"
          :max="max"
          :aria-labelledby="titleId"
        />
      </span>
    </div>
    <FieldError v-if="shown"
                :id="errorId"
                data-row-error
                class="mt-1"
                :problem="shown"
    />
  </div>
</template>
