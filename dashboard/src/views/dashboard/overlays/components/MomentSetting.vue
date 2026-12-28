<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The control of a setting about time: a time, a date, both, a time zone, or a length in minutes and seconds.
// A date with a time is typed on this device's clock and saved as one moment, so every device means the same one.
import { ref, watch } from 'vue';

import type { WidgetSettingsField } from '@/api/widgets';
import DurationInput from '@/components/layout/DurationInput.vue';
import TimezoneSelect from '@/components/layout/TimezoneSelect.vue';
import { Input } from '@/components/ui/input';
import type { JsonValue } from '@/lib/json';
import { numberOrNull } from '@/lib/number';
import { fromLocalInput, toLocalInput } from '@/lib/time';

const props = defineProps<{
  field: WidgetSettingsField;
  value: JsonValue | undefined;
  labelledby: string;
}>();
const emit = defineEmits<{ update: [value: string | number] }>();

const shortest = numberOrNull(props.field.min) ?? 0;
const longest = numberOrNull(props.field.max) ?? Number.POSITIVE_INFINITY;

function savedText(): string {
  return typeof props.value === 'string'
    ? props.value
    : '';
}

function savedLength(): number {
  return numberOrNull(String(props.value ?? '')) ?? 0;
}

function localText(): string {
  const saved = savedText();

  return Number.isNaN(Date.parse(saved))
    ? ''
    : toLocalInput(saved);
}

function momentOf(local: string): string {
  return local === ''
    ? ''
    : fromLocalInput(local);
}

const local = ref(localText());
const length = ref(savedLength());

// A half-typed length is not sent; leaving the field puts the last good length back.
function restoreLength(): void {
  length.value = savedLength();
}

// What the person is typing stays; a value from outside (Reset, Discard) replaces it.
watch(() => props.value, () => {
  if (momentOf(local.value) !== savedText()) {
    local.value = localText();
  }

  restoreLength();
});

function onMoment(typed: string | number): void {
  local.value = String(typed);
  emit('update', momentOf(local.value));
}

function onLength(seconds: number): void {
  length.value = seconds;

  if (seconds >= shortest && seconds <= longest) {
    emit('update', seconds);
  }
}
</script>

<template>
  <DurationInput
    v-if="field.type === 'duration'"
    :model-value="length"
    :min="shortest"
    :max="longest"
    :aria-labelledby="labelledby"
    @update:model-value="onLength"
    @blur="restoreLength"
  />
  <TimezoneSelect
    v-else-if="field.type === 'timezone'"
    :model-value="savedText()"
    :aria-labelledby="labelledby"
    @update:model-value="emit('update', $event)"
  />
  <Input
    v-else-if="field.type === 'datetime'"
    type="datetime-local"
    max="9999-12-31T23:59"
    :model-value="local"
    :aria-labelledby="labelledby"
    @update:model-value="onMoment"
  />
  <Input
    v-else
    :type="field.type === 'date' ? 'date' : 'time'"
    :model-value="savedText()"
    :aria-labelledby="labelledby"
    @update:model-value="emit('update', String($event))"
  />
</template>
