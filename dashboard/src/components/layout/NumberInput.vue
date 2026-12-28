<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts" generic="Value extends number | string">
// The one number box. The model never becomes 0 by accident: while the box is empty the model keeps its last
// number, and leaving the box shows that number again. With optional an empty box is a real choice and sends ''.
// Inside a Field (or a NumberRow) it names its own range under the field when the number is outside min and max.
import { ref, watch } from 'vue';

import { Input } from '@/components/ui/input';
import { useFieldControl, type FieldProblem } from '@/composables/useTouched';

const props = withDefaults(defineProps<{
  min?: number;
  max?: number;
  step?: number;
  optional?: boolean;
  // The form keeps this number as text, so the box sends text.
  asText?: boolean;
}>(), {
  min: undefined,
  max: undefined,
  step: 1,
  optional: false,
  asText: false,
});

const value = defineModel<Value>({ required: true });
const text = ref<string>(shown(value.value));

function parsed(raw: number | string): number | '' {
  const next = Number(raw);

  return String(raw).trim() === '' || !Number.isFinite(next)
    ? ''
    : next;
}

function shown(current: number | string): string {
  return String(parsed(current));
}

// The box keeps what the person is typing; a value that arrives from outside rewrites it.
watch(value, (next) => {
  if (parsed(text.value) !== parsed(next)) {
    text.value = shown(next);
  }
});

function type(typed: string | number): void {
  text.value = String(typed);

  const next = parsed(text.value);

  if (next === '' && !props.optional) return;

  value.value = (props.asText
    ? String(next)
    : next) as Value;
}

function restore(): void {
  text.value = shown(value.value);
}

function rangeProblem(current: number): FieldProblem | undefined {
  const { min, max } = props;
  const tooLow = min !== undefined && current < min;
  const tooHigh = max !== undefined && current > max;

  if (!tooLow && !tooHigh)
    return undefined;

  if (min !== undefined && max !== undefined)
    return {
      key: 'common.wrong.between',
      params: { min, max },
    };

  return min === undefined
    ? {
        key: 'common.wrong.atMost',
        params: { max: max ?? current },
      }
    : {
        key: 'common.wrong.atLeast',
        params: { min },
      };
}

useFieldControl(() => {
  const current = parsed(value.value);

  if (current === '')
    return undefined;

  if (props.step === 1 && !Number.isInteger(current))
    return { key: 'common.wrong.whole' };

  return rangeProblem(current);
});
</script>

<template>
  <Input
    type="number"
    :inputmode="step === 1 ? 'numeric' : 'decimal'"
    :model-value="text"
    :min="min"
    :max="max"
    :step="step"
    @update:model-value="type"
    @blur="restore"
    @keydown.enter="restore"
  />
</template>
