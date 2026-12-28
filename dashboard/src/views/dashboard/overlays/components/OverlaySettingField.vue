<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { JsonObject, JsonValue } from '@/lib/json';
// One settings field: its label and help on the left, the control its type asks for,
// and Reset when the value differs from the default (12-overlays.html:304-313).
// A JSON setting gets a control per key; a value no control can hold says it is set in the code.
import RotateCcw from '~icons/nnz/arrow-counter-clockwise';
import ChevronDown from '~icons/nnz/chevron-down';
import ChevronRight from '~icons/nnz/chevron-right';
import { computed, ref, useId } from 'vue';

import type { PickerKind } from '@/api/pipelines';
import type { WidgetSettingsField } from '@/api/widgets';
import AssetPicker from '@/components/layout/AssetPicker.vue';
import MultiChoice from '@/components/layout/MultiChoice.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Button } from '@/components/ui/button';
import { ColorPicker } from '@/components/ui/color-picker';
import { FieldInfo } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { ensureWords } from '@/i18n';
import { numberOrNull } from '@/lib/number';
import { humanize } from '@/lib/text';
import StepPicker from '@/views/dashboard/pipelines/components/StepPicker.vue';

import { overlayWords } from '../words';

import { assetKindOf, type AssetKind } from './assetLink';
import MomentSetting from './MomentSetting.vue';
import SettingGroup from './SettingGroup.vue';
import {
  clampNumber,
  cleanColor,
  defaultOf,
  objectOf,
  parsedJson,
  pickedWords,
  pickerOf,
  textListOf,
  withoutCodeEditorNote,
} from './settingField';
import StringListEditor from './StringListEditor.vue';

void ensureWords(overlayWords);

const props = defineProps<{
  field: WidgetSettingsField;
  value: JsonValue | undefined;
  changed: boolean;
}>();
const emit = defineEmits<{ update: [value: JsonValue | undefined]; reset: [] }>();

const text = useLocalizedText();
const titleId = useId();

// A picked field drops the "ID" from its words; a JSON field edited here drops the "edited in the code editor" note.
function plain(words: string): string {
  const picked = pickerKind.value
    ? pickedWords(words)
    : words;

  return group.value || textList.value
    ? withoutCodeEditorNote(picked)
    : picked;
}

const declaredLabel = computed<string>(() => text(props.field.label, humanize(props.field.key)));
const label = computed<string>(() => plain(declaredLabel.value));
const help = computed<string>(() =>
  props.field.help
    ? plain(text(props.field.help, ''))
    : '');

interface Choice {
  value: string;
  label: string;
}
const choices = computed<Choice[]>(() =>
  (props.field.options ?? []).map((option) => ({
    value: option.value,
    label: text(option.label, humanize(option.value)),
  }) as const satisfies Choice),
);
const chosenLabel = computed<string>(
  () =>
    choices.value.find((choice) => choice.value === props.value)?.label ??
    String(props.value ?? ''),
);
const picked = computed<string[]>(() =>
  Array.isArray(props.value)
    ? props.value.map(String)
    : [],
);
const shown = computed<string>(() =>
  props.value === null || props.value === undefined
    ? ''
    : String(props.value),
);
// A text field that names a kind of thing the bot can list (a reward, an OBS input) is picked from that list.
const pickerKind = computed<PickerKind | null>(() => pickerOf(props.field));
// A text field that links to an image or a sound is picked from the channel's files.
const assetKind = computed<AssetKind | null>(() =>
  props.field.type === 'text'
    ? assetKindOf(props.field.key, shown.value)
    : null);
// A group, or a JSON setting that holds an object, is edited key by key; a JSON list of texts row by row.
const structured = computed(() => parsedJson(props.value));
const group = computed<JsonObject | null>(() => {
  if (props.field.type === 'group')
    return objectOf(props.value) ?? {};

  return props.field.type === 'json'
    ? objectOf(structured.value)
    : null;
});
// A group of plain values (no nested parts) stays closed until opened, so a long one never fills the screen.
const flat = computed<boolean>(() =>
  group.value !== null &&
  Object.values(group.value).every((part) => part === null || typeof part !== 'object' || Array.isArray(part)));
const opened = ref<boolean>(false);
const textList = computed<string[] | null>(() => {
  if (props.field.type === 'list')
    return picked.value;

  return props.field.type === 'json'
    ? textListOf(structured.value)
    : null;
});
const wide = computed<boolean>(() =>
  ['multiselect', 'list', 'group', 'json'].includes(props.field.type));
// A number is short, so it stays on the line of its name while the longest word of that name fits.
const short = computed<boolean>(() => props.field.type === 'number');
const controlWidth = computed<string>(() => {
  if (short.value)
    return 'w-24 @lg:w-80';

  return wide.value
    ? 'w-full'
    : 'w-full @lg:w-80';
});
const aboutTime = computed<boolean>(() =>
  ['time', 'date', 'datetime', 'timezone', 'duration'].includes(props.field.type));
const known = computed<boolean>(() =>
  aboutTime.value || wide.value ||
  ['bool', 'number', 'text', 'color', 'select'].includes(props.field.type));

// The number is held inside min and max on change; the box shows the held value even when it did not move.
function onNumber(event: Event): void {
  const box = event.target as HTMLInputElement;
  const next = clampNumber(box.value, props.field, props.value);

  box.value = String(next);
  // The box keeps its own text, so it hears the held number the same way it hears a typed one.
  box.dispatchEvent(new Event('input'));
  emit('update', next);
}
</script>

<template>
  <div
    :data-setting="field.key"
    :data-changed="changed"
    class="flex flex-wrap items-center gap-x-3 gap-y-2"
    :class="{ 'px-3 py-2': field.type !== 'bool' }"
  >
    <!-- Reset sits between the name and the control and takes no room while the value is the default. -->
    <SettingRow
      v-if="field.type === 'bool'"
      class="min-w-0 flex-1"
      :model-value="value === true"
      :title="label"
      :info="help || undefined"
      @update:model-value="emit('update', $event)"
    >
      <template v-if="changed" #action>
        <Button
          data-reset
          class="-my-1 flex-none"
          variant="ghost"
          size="icon"
          :aria-label="$t('dashboard.overlays.detail.settings.reset', { name: label })"
          :title="$t('dashboard.overlays.detail.settings.reset', { name: label })"
          @click.prevent="emit('reset')"
        >
          <RotateCcw aria-hidden="true" />
        </Button>
      </template>
    </SettingRow>
    <template v-else>
      <span
        data-setting-head
        class="flex flex-1 items-center gap-1"
        :class="short ? 'min-w-min' : 'min-w-40'"
      >
        <span class="min-w-0 flex-1">
          <span class="flex items-center gap-1">
            <span :id="titleId" class="min-w-0 text-sm font-medium wrap-break-word">{{ label }}</span>
            <FieldInfo v-if="help">{{ help }}</FieldInfo>
          </span>
        </span>
        <Button
          v-if="flat"
          data-field-toggle
          class="flex-none"
          variant="ghost"
          size="icon"
          :aria-label="$t('dashboard.overlays.detail.settings.open', { name: label })"
          :aria-expanded="opened"
          @click="opened = !opened"
        >
          <ChevronDown v-if="opened" aria-hidden="true" />
          <ChevronRight v-else aria-hidden="true" />
        </Button>
        <Button
          v-if="changed && known"
          data-reset
          class="-my-2 flex-none"
          variant="ghost"
          size="icon"
          :aria-label="$t('dashboard.overlays.detail.settings.reset', { name: label })"
          :title="$t('dashboard.overlays.detail.settings.reset', { name: label })"
          @click="emit('reset')"
        >
          <RotateCcw aria-hidden="true" />
        </Button>
      </span>
    </template>

    <span
      v-if="field.type !== 'bool'"
      class="flex min-w-0 items-center gap-1"
      :class="controlWidth"
    >
      <!-- A field whose default is empty can be cleared again; every other empty box goes back to its number. -->
      <NumberInput
        v-if="field.type === 'number'"
        class="min-w-0 flex-1"
        :min="numberOrNull(field.min) ?? undefined"
        :max="numberOrNull(field.max) ?? undefined"
        :step="numberOrNull(field.step) ?? 1"
        :optional="field.default === ''"
        :model-value="shown"
        :aria-labelledby="titleId"
        @change="onNumber"
      />
      <MomentSetting
        v-else-if="aboutTime"
        class="min-w-0 flex-1"
        :field="field"
        :value="value"
        :labelledby="titleId"
        @update="emit('update', $event)"
      />
      <ColorPicker
        v-else-if="field.type === 'color'"
        data-swatch
        class="min-w-0 flex-1 font-mono"
        :model-value="shown"
        :label="label"
        :placeholder="String(defaultOf(field) ?? '')"
        @update:model-value="emit('update', cleanColor($event))"
      />
      <StepPicker
        v-else-if="field.type === 'text' && pickerKind"
        :id="titleId + '-picker'"
        class="min-w-0 flex-1"
        :kind="pickerKind"
        :value="shown"
        :required="false"
        @change="emit('update', $event ?? '')"
      />
      <AssetPicker
        v-else-if="assetKind"
        class="min-w-0 flex-1"
        :value="shown"
        :kind="assetKind"
        :label="label"
        @update="emit('update', $event)"
      />
      <Input
        v-else-if="field.type === 'text'"
        class="min-w-0 flex-1"
        :model-value="shown"
        :aria-labelledby="titleId"
        @update:model-value="emit('update', String($event))"
      />
      <Select
        v-else-if="field.type === 'select'"
        :model-value="shown"
        @update:model-value="emit('update', String($event))"
      >
        <SelectTrigger class="min-w-0 flex-1" :aria-labelledby="titleId">
          <SelectValue>{{ chosenLabel }}</SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="choice in choices" :key="choice.value" :value="choice.value">
            {{ choice.label }}
          </SelectItem>
        </SelectContent>
      </Select>
      <MultiChoice
        v-else-if="field.type === 'multiselect'"
        class="min-w-0 flex-1"
        :options="choices"
        :model-value="picked"
        :aria-labelledby="titleId"
        @update:model-value="emit('update', $event)"
      />
      <StringListEditor
        v-else-if="textList"
        class="min-w-0 flex-1"
        :items="textList"
        @update="emit('update', $event)"
      />
      <SettingGroup
        v-else-if="group && (!flat || opened)"
        class="min-w-0 flex-1"
        :value="group"
        @update="emit('update', $event)"
      />
      <p
        v-else-if="!group"
        data-in-code
        class="min-w-0 flex-1 text-sm text-muted-foreground"
      >
        {{ $t('dashboard.overlays.detail.settings.inCode') }}
      </p>
    </span>
  </div>
</template>
