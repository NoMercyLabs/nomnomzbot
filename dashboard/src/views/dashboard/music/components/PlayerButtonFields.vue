<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->

<script setup lang="ts">
// The edit options of one player button: its icon, its label and the settings of its action, the same
// settings the Stream Deck plugin key asks for. The settings use the pipeline editor's step fields, read from
// the bot's own action catalog.
import ChevronDown from '~icons/nnz/chevron-down';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useMusicDevices } from '@/api/music';
import type { PipelineActionDescriptor } from '@/api/pipelines';
import { buttonProblems, MAX_BUTTON_LABEL } from '@/api/playerButtons';
import { Button } from '@/components/ui/button';
import { Field, FieldError, FieldGroup, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { ensureWords } from '@/i18n';
import type { JsonValue } from '@/lib/json';
import { sortedByText } from '@/lib/order';
import { humanize } from '@/lib/text';
import StepField from '@/views/dashboard/pipelines/components/StepField.vue';
import { pipelineWords } from '@/views/dashboard/pipelines/components/stepWords';
import {
  actionRows,
  choiceContext,
  settingsAfter,
  type FieldRow,
} from '@/views/dashboard/pipelines/components/stepFields';

import { settingProblems, stepOf, type DraftButton } from './playerButtonDraft';
import { PLAYER_ICON_KEYS, playerIcon } from './playerIcons';

const props = defineProps<{
  button: DraftButton;
  descriptor: PipelineActionDescriptor | undefined;
  // True once the person tried to save: a problem shows then, not while the button is still being filled in.
  checked: boolean;
}>();

const emit = defineEmits<{
  change: [button: DraftButton];
}>();

const { t, te } = useI18n();
const { channelId } = useCurrentChannel();
const text = useLocalizedText();
const page = 'dashboard.music.now.buttons.editor';

// The field itself keeps this quiet until the person leaves it or saves.
const labelProblem = computed<string | undefined>(() => {
  const key = buttonProblems(props.button).label;

  return key === undefined
    ? undefined
    : t(key, { max: MAX_BUTTON_LABEL });
});

// The fields speak with the pipeline editor's words, which the music page does not load itself. The
// lookup does not notify a render, so their arrival flips this flag and the fields redraw.
const wordsReady = ref(false);

void ensureWords(pipelineWords).then(() => {
  wordsReady.value = true;
});

const rows = computed(() => {
  const step = stepOf(props.button);

  if (step === undefined || !wordsReady.value)
    return [];

  return actionRows(step, props.descriptor, {
    t,
    te,
    text,
  });
});

const fieldProblems = computed(() =>
  new Map(
    (props.checked && wordsReady.value
      ? settingProblems(props.button, props.descriptor, { t, te })
      : []
    ).map((problem) =>
      [problem.field, problem.message]),
  ));

// The plugin picks the playback device from the music account's own devices; so does the dashboard. With no
// device known yet the bot's text field stays, so a device id can still be set.
const devices = useMusicDevices(() =>
  props.button.actionType === 'music_transfer_device'
    ? channelId.value
    : null);
const deviceChoices = computed(() =>
  sortedByText(devices.data.value ?? [], (device) => device.name));
const deviceRow = computed(() =>
  (devices.data.value?.length ?? 0) > 0
    ? rows.value.find((row) =>
        row.name === 'deviceId')
    : undefined);
const plainRows = computed(() =>
  rows.value.filter((row) =>
    row !== deviceRow.value));
const deviceId = computed(() => {
  const value = props.button.parameters.deviceId;

  return typeof value === 'string'
    ? value
    : '';
});

const context = computed(() =>
  choiceContext(rows.value));

function patch(over: Partial<DraftButton>): void {
  emit('change', { ...props.button, ...over });
}

function setting(row: FieldRow, value: JsonValue | undefined): void {
  const written = settingsAfter(rows.value, row, value);
  const parameters = { ...props.button.parameters, ...written };

  for (const name of Object.keys(parameters)) {
    if (parameters[name] === undefined) {
      delete parameters[name];
    }
  }

  patch({ parameters });
}
</script>

<template>
  <FieldGroup data-player-button-fields class="gap-4">
    <Field :error="labelProblem">
      <FieldLabel for="player-button-label">{{ $t(`${page}.label`) }}</FieldLabel>
      <div class="flex items-start gap-2">
        <Popover>
          <PopoverTrigger as-child>
            <Button
              type="button"
              variant="outline"
              data-button-icon
              class="group shrink-0 gap-1! px-2!"
              :aria-label="$t(`${page}.icon`)"
            >
              <component :is="playerIcon(button.icon)" class="size-5" aria-hidden="true" />
              <ChevronDown
                class="text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
                aria-hidden="true"
              />
            </Button>
          </PopoverTrigger>
          <PopoverContent align="start" class="grid w-auto grid-cols-7 gap-1 p-2">
            <!-- list-order: icons show with no text, so they stay in the order the icon set is drawn -->
            <Button
              v-for="key in PLAYER_ICON_KEYS"
              :key="key"
              type="button"
              size="icon"
              :variant="key === button.icon ? 'secondary' : 'ghost'"
              :data-icon-option="key"
              :aria-label="humanize(key)"
              :title="humanize(key)"
              @click="patch({ icon: key })"
            >
              <component :is="playerIcon(key)" class="size-5" aria-hidden="true" />
            </Button>
          </PopoverContent>
        </Popover>
        <Input
          id="player-button-label"
          data-button-label
          :model-value="button.label"
          :maxlength="MAX_BUTTON_LABEL + 20"
          :placeholder="$t(`${page}.labelPlaceholder`)"
          @update:model-value="patch({ label: String($event) })"
        />
      </div>
    </Field>
    <Field v-if="deviceRow" data-step-field="deviceId">
      <FieldLabel for="player-button-device">{{ $t(`${page}.device`) }}</FieldLabel>
      <Select :model-value="deviceId" @update:model-value="setting(deviceRow, String($event))">
        <SelectTrigger id="player-button-device" class="w-full">
          <SelectValue :placeholder="$t(`${page}.devicePlaceholder`)" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem v-for="device in deviceChoices" :key="device.id" :value="device.id">
            {{ device.name }}
          </SelectItem>
        </SelectContent>
      </Select>
      <FieldError v-if="fieldProblems.has('deviceId')" data-field-problem>
        {{ fieldProblems.get('deviceId') }}
      </FieldError>
    </Field>
    <!-- list-order: the settings of one action keep the order of the bot's action catalog, as in the pipeline editor -->
    <StepField
      v-for="row in plainRows"
      :key="`${button.key}:${button.actionType}:${row.name}`"
      :row="row"
      :context="context"
      :problem="fieldProblems.get(row.name)"
      @change="setting(row, $event)"
    />
  </FieldGroup>
</template>
