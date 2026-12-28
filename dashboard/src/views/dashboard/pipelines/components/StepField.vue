<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { JsonValue } from '@/lib/json';
// One setting of a step in the inspector, with the control its kind needs. Text and numbers hand their value
// over when the field is left or Enter is pressed, so one typed value is one undo step. An emptied field hands
// over undefined: the step saves without the setting.
// list-order: the tokens keep the order the step declares them in.
import { computed, ref, useId, watch } from 'vue';

import ChevronDown from '~icons/nnz/chevron-down';
import Quote from '~icons/nnz/quote';

import TemplateField from '@/components/layout/TemplateField.vue';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';

import type { OptionContext, PickerKind } from '@/api/pipelines';
import { Field, FieldContent, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { Textarea } from '@/components/ui/textarea';

import ListField from './ListField.vue';
import MultiChoice from '@/components/layout/MultiChoice.vue';

import MapField from './MapField.vue';
import type { FieldRow } from './stepFields';
import StepPicker from './StepPicker.vue';
import TtsSegmentsField from './TtsSegmentsField.vue';
import { valueText } from './stepWords';

// The text earlier steps hold (stepChain.ts), offered on a template field so a step can reuse those words.
export type EarlierOption = {
  key: string;
  label: string;
  text: string;
};

const props = withDefaults(defineProps<{
  row: FieldRow;
  context?: OptionContext;
  earlier?: EarlierOption[];
  variables?: string[];
  // What starts the pipeline, so the template helpers narrow to that trigger.
  eventType?: string;
  // What is wrong with this setting and how to fix it; unset when the setting is fine.
  problem?: string;
}>(), {
  problem: undefined,
  context: undefined,
  earlier: () => [],
  variables: () => [],
  eventType: undefined,
});

function useToken(token: string): void {
  draft.value = draft.value.trim() === ''
    ? token
    : `${draft.value.trimEnd()} ${token}`;

  emit('change', draft.value);
}

function useEarlier(option: EarlierOption): void {
  draft.value = option.text;

  if (option.text !== text.value) {
    emit('change', option.text);
  }
}

const emit = defineEmits<{ change: [value: JsonValue | undefined] }>();

const id = useId();
const text = computed(() => valueText(props.row.value) ?? '');

// The chosen values of a choices field; a saved value that is not a list chooses nothing.
const chosenValues = computed(() =>
  Array.isArray(props.row.value)
    ? props.row.value.filter((item): item is string => typeof item === 'string')
    : []);

// A templated text field edits a local draft and hands it over when focus leaves the field.
const draft = ref(text.value);

// A setting that names a thing and also takes a template shows the list for an item and the template field
// for a template (a value with a brace); the switch beside it overrides that until the value changes.
const chosenMode = ref<boolean | null>(null);
const asTemplate = computed(() =>
  chosenMode.value ?? text.value.includes('{'));

watch(text, (value: string): void => {
  draft.value = value;
  chosenMode.value = null;
});

function commitDraft(event: FocusEvent): void {
  const next = event.relatedTarget;

  const field = event.currentTarget;

  if (next instanceof Node && field instanceof Node && field.contains(next)) return;

  if (draft.value === text.value) return;

  emit('change', draft.value.trim() === ''
    ? undefined
    : draft.value);
}

function typed(event: Event): void {
  const raw = (event.target as HTMLInputElement | HTMLTextAreaElement).value;

  if (raw.trim() === '') {
    emit('change', undefined);
  } else {
    emit('change', props.row.control === 'number'
      ? Number(raw)
      : raw);
  }
}
</script>

<template>
  <TtsSegmentsField v-if="row.control === 'tts_segments'" :row="row" @change="emit('change', $event)" />
  <Field
    v-else-if="row.control === 'switch'"
    :data-step-field="row.name"
    orientation="horizontal"
    class="gap-3"
  >
    <FieldContent>
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="id">{{ row.label }}</FieldLabel>
        <FieldInfo v-if="row.help && !row.disabled">{{ row.help }}</FieldInfo>
      </div>
      <p v-if="row.help && row.disabled" class="m-0 text-xs text-muted-foreground">{{ row.help }}</p>
    </FieldContent>
    <Switch
      :id="id"
      :model-value="row.value === true"
      :disabled="row.disabled === true"
      @update:model-value="emit('change', $event)"
    />
  </Field>
  <div
    v-else-if="row.templated && (row.control === 'line' || row.control === 'lines')"
    :data-step-field="row.name"
    @focusout="commitDraft"
  >
    <TemplateField
      v-model="draft"
      context="pipeline"
      :rows="row.control === 'lines' ? 3 : 1"
      :label="row.label"
      :help="row.help"
      :event-type="eventType"
      :local-names="variables"
    />
    <p v-if="problem" data-field-problem class="m-0 mt-1 text-xs text-destructive">{{ problem }}</p>
    <div v-if="row.tokens?.length" class="mt-1 flex flex-wrap gap-1">
      <Button
        v-for="item in row.tokens"
        :key="item.token"
        :data-token="item.token"
        type="button"
        variant="outline"
        size="sm"
        @click="useToken(item.token)"
      >
        {{ item.label }}
      </Button>
    </div>
    <DropdownMenu v-if="earlier.length > 0">
      <DropdownMenuTrigger as-child>
        <Button
          data-earlier-text
          type="button"
          variant="ghost"
          size="sm"
          class="mt-1"
        >
          <Quote aria-hidden="true" />
          {{ $t('dashboard.pipelines.workbench.inspector.earlier.button') }}
          <ChevronDown aria-hidden="true" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" class="max-w-80">
        <DropdownMenuLabel>{{ $t('dashboard.pipelines.workbench.inspector.earlier.label') }}</DropdownMenuLabel>
        <DropdownMenuItem
          v-for="option in earlier"
          :key="option.key"
          :data-earlier-option="option.key"
          class="flex-col items-start gap-0.5"
          @select="useEarlier(option)"
        >
          <span class="text-xs text-muted-foreground">{{ option.label }}</span>
          <span class="line-clamp-2 wrap-break-word">{{ option.text }}</span>
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  </div>
  <div
    v-else-if="row.templated && row.control === 'pick'"
    :data-step-field="row.name"
    class="flex flex-col items-start gap-1"
    @focusout="commitDraft"
  >
    <TemplateField
      v-if="asTemplate"
      v-model="draft"
      class="w-full"
      context="pipeline"
      :rows="1"
      :label="row.label"
      :help="row.help"
      :event-type="eventType"
      :local-names="variables"
    />
    <Field v-else class="w-full gap-1.5">
      <div class="flex items-center gap-1.5">
        <FieldLabel :for="id">{{ row.label }}</FieldLabel>
        <FieldInfo v-if="row.help">{{ row.help }}</FieldInfo>
      </div>
      <StepPicker
        :id="id"
        :kind="row.kind as PickerKind"
        :value="text"
        :required="row.required"
        :context="context"
        @change="emit('change', $event)"
      />
    </Field>
    <p v-if="problem" data-field-problem class="m-0 text-xs text-destructive">{{ problem }}</p>
    <Button
      data-pick-mode
      type="button"
      variant="ghost"
      size="sm"
      @click="chosenMode = !asTemplate"
    >
      {{ $t(asTemplate
        ? 'dashboard.pipelines.workbench.picker.chooseItem'
        : 'dashboard.pipelines.workbench.picker.typeTemplate') }}
    </Button>
  </div>
  <Field v-else :data-step-field="row.name" class="gap-1.5">
    <div class="flex items-center gap-1.5">
      <FieldLabel :for="id">{{ row.label }}</FieldLabel>
      <FieldInfo v-if="(row.help && row.control !== 'list') || row.templated">
        <template v-if="row.control !== 'list'">{{ row.help }}</template>
        <template v-if="row.templated">{{ $t('dashboard.pipelines.workbench.inspector.templated') }}</template>
      </FieldInfo>
    </div>
    <Select
      v-if="row.control === 'choice'"
      :model-value="text"
      @update:model-value="emit('change', String($event))"
    >
      <SelectTrigger :id="id" class="w-full">
        <SelectValue :placeholder="row.placeholder ?? $t('dashboard.pipelines.workbench.inspector.notSet')" />
      </SelectTrigger>
      <SelectContent>
        <SelectItem v-for="choice in row.choices" :key="choice.value" :value="choice.value">
          {{ choice.label }}
        </SelectItem>
      </SelectContent>
    </Select>
    <MultiChoice
      v-else-if="row.control === 'choices'"
      :id="id"
      :options="row.choices"
      :model-value="chosenValues"
      @update:model-value="emit('change', $event.length > 0 ? $event : undefined)"
    />
    <StepPicker
      v-else-if="row.control === 'pick'"
      :id="id"
      :kind="row.kind as PickerKind"
      :value="text"
      :required="row.required"
      :context="context"
      @change="emit('change', $event)"
    />
    <ListField
      v-else-if="row.control === 'list'"
      :id="id"
      :value="row.value"
      :templated="row.templated"
      :variables="variables"
      :event-type="eventType"
      :max-items="row.maxItems"
      @change="emit('change', $event)"
    />
    <MapField
      v-else-if="row.control === 'map'"
      :id="id"
      :value="row.value"
      @change="emit('change', $event)"
    />
    <Textarea
      v-else-if="row.control === 'lines'"
      :id="id"
      :model-value="text"
      rows="3"
      @change="typed"
    />
    <Input
      v-else-if="row.control === 'line' || row.control === 'number'"
      :id="id"
      :type="row.control === 'number' ? 'number' : 'text'"
      :model-value="text"
      :placeholder="row.placeholder"
      @change="typed"
    />
    <p v-else :id="id" class="m-0 text-sm wrap-break-word" :class="text === '' && 'text-muted-foreground'">
      {{ text || $t('dashboard.pipelines.workbench.inspector.notSet') }}
    </p>
    <p v-if="problem" data-field-problem class="m-0 text-xs text-destructive">{{ problem }}</p>
    <p v-if="row.control === 'list' && row.help" data-list-help class="m-0 text-xs text-muted-foreground">
      {{ row.help }}
    </p>
  </Field>
</template>
