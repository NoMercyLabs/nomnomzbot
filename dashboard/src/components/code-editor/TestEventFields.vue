<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The values of a test event, each with the control that fits it. `edits` holds only what the person changed; the
// bot fills in the rest from its own sample.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Switch } from '@/components/ui/switch';
import type { EditorVariables, TestTrigger } from '@/composables/useEditorBridge';
import { humanize } from '@/lib/text';

import { changedValues, testEventFields, type TestEventField } from './test-event';

const props = defineProps<{
  trigger: TestTrigger | null;
  // The values the code asks for by name.
  reads: readonly string[];
}>();

const edits = defineModel<EditorVariables>({ required: true });

const { t, te } = useI18n();

const fields = computed<TestEventField[]>(() => testEventFields(props.trigger, props.reads));

function labelOf(name: string): string {
  const key = `codeEditor.testRun.fields.${name.replaceAll('.', '_')}`;

  return te(key)
    ? t(key)
    : humanize(name);
}

function valueOf(field: TestEventField): string {
  return edits.value[field.name] ?? field.value;
}

function change(field: TestEventField, value: string): void {
  edits.value = { ...edits.value, ...changedValues(props.trigger, field.name, value) };
}

// OBS writes True where Twitch events write true; the switch keeps the event's own spelling.
function flip(field: TestEventField, on: boolean): void {
  const isCapital = field.value.startsWith('T') || field.value.startsWith('F');
  const spelled = String(on);

  change(field, isCapital
    ? humanize(spelled)
    : spelled);
}

// A number or a name cannot be empty in a real event, so an emptied one goes back to the sample's value. A value
// only the code asks for goes back to not being there.
function restoreEmpty(field: TestEventField): void {
  const isOptional = field.kind === 'text' && field.name !== 'user' && field.value !== '';

  if (valueOf(field) !== '' || isOptional) return;

  const restored = Object.keys(changedValues(props.trigger, field.name, ''));

  edits.value = Object.fromEntries(
    Object.entries(edits.value).filter(([name]) => !restored.includes(name)),
  );
}
</script>

<template>
  <template v-for="field in fields" :key="field.name">
    <Field v-if="field.kind === 'switch'" orientation="horizontal">
      <FieldLabel :for="`test-event-${field.name}`">{{ labelOf(field.name) }}</FieldLabel>
      <Switch
        :id="`test-event-${field.name}`"
        :model-value="valueOf(field).toLowerCase() === 'true'"
        :data-test-event-field="field.name"
        @update:model-value="flip(field, $event)"
      />
    </Field>
    <Field v-else>
      <FieldLabel :for="`test-event-${field.name}`">{{ labelOf(field.name) }}</FieldLabel>
      <Input
        :id="`test-event-${field.name}`"
        :type="field.kind"
        min="0"
        step="any"
        :model-value="valueOf(field)"
        :data-test-event-field="field.name"
        @update:model-value="change(field, String($event))"
        @change="restoreEmpty(field)"
      />
    </Field>
  </template>
</template>
