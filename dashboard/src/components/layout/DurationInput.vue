<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A length of time typed as minutes and seconds ("4:30"). The model stays in seconds, the unit the API takes,
// so nobody does the math. Bare digits are minutes, or seconds with bare="seconds" for short waits. Text that
// is not a length sends NaN, which fails any range check in the parent. Once the person left the box it flags
// itself when the value is NaN or outside min and max (seconds), and the Field around it names the rule.
// Stoney 2026-10-18: Longest song, in seconds, needs to be minutes: don't make the user do math.
// Whole days read "1 day", never "1440:00".
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { Input } from '@/components/ui/input';
import { useFieldControl, type FieldProblem } from '@/composables/useTouched';
import { parseLength, typedLength } from '@/lib/time';

const props = withDefaults(defineProps<{
  min?: number;
  max?: number;
  bare?: 'minutes' | 'seconds';
  // An empty field is allowed: the value is then NaN and the field does not flag itself.
  optional?: boolean;
}>(), {
  min: 0,
  max: Number.POSITIVE_INFINITY,
  bare: 'minutes',
  optional: false,
});

const seconds = defineModel<number>({ required: true });
const { locale } = useI18n();
const text = ref(shown(seconds.value));

function shown(value: number): string {
  return Number.isNaN(value)
    ? ''
    : typedLength(value, locale.value);
}

function parsed(value: string): number {
  return parseLength(value, locale.value, props.bare === 'seconds'
    ? 1
    : 60);
}

// The words for a day follow the language on screen.
watch(locale, () => {
  text.value = shown(seconds.value);
});

// The field keeps what the person is typing; a value that arrives from outside rewrites it.
watch(seconds, (next: number) => {
  if (!Object.is(parsed(text.value), next)) {
    text.value = shown(next);
  }
});

function typed(value: string | number): void {
  text.value = String(value);
  seconds.value = parsed(text.value);
}

const invalid = computed<boolean>(() => {
  if (props.optional && text.value.trim() === '')
    return false;

  return !(seconds.value >= props.min && seconds.value <= props.max);
});

const left = ref<boolean>(false);

useFieldControl((): FieldProblem | undefined => {
  if (!invalid.value)
    return undefined;

  if (Number.isNaN(seconds.value))
    return { key: 'common.wrong.length' };

  const min = typedLength(props.min, locale.value);

  return Number.isFinite(props.max)
    ? {
        key: 'common.wrong.between',
        params: {
          min,
          max: typedLength(props.max, locale.value),
        },
      }
    : {
        key: 'common.wrong.atLeast',
        params: { min },
      };
});
</script>

<template>
  <Input
    :model-value="text"
    type="text"
    inputmode="numeric"
    placeholder="m:ss"
    v-bind="left && invalid ? { 'aria-invalid': true } : {}"
    @update:model-value="typed"
    @blur="left = true"
  />
</template>
