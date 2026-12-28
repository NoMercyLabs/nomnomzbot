<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open mini-game beside the list: its bet limits, odds, payout, cooldown, who can play and plays per stream.
// The category is read-only: a gambling game keeps the server's cooldown floor, whatever the owner types.
import { computed } from 'vue';

import { useSaveGameConfig, useSetGameEnabled, type GameConfig } from '@/api/games';
import { gameStandings } from '@/api/vocabulary';
import DurationInput from '@/components/layout/DurationInput.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import {
  configOf,
  formOfConfig,
  hasStandardValue,
  limitFieldsFor,
  stepOf,
  type GameConfigForm,
} from '../gameConfigForm';

const props = defineProps<{ config: GameConfig; name: string }>();

const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveGameConfig(channelId);
const setEnabled = useSetGameEnabled(channelId);

const floorSeconds = computed(() => Number(props.config.cooldownFloorSeconds));

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<GameConfigForm>({
  saved: () => formOfConfig(props.config),
  send: (draft) => save.mutateAsync(configOf(draft, props.config)),
});

async function flip(enabled: boolean): Promise<void> {
  await attempt(() => setEnabled.mutateAsync({ config: props.config, enabled }));
}
</script>

<template>
  <ResourceEditor
    data-game-editor
    :title="name"
    :writable="can('economy:games:write')"
    :deletable="false"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    @save="submit"
    @discard="discard"
  >
    <template #actions>
      <LabeledSwitch
        action="economy:games:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="config.isEnabled"
        :disabled="setEnabled.isPending.value || save.isPending.value"
        @update:model-value="flip"
      />
    </template>
    <p class="text-sm text-muted-foreground">{{ $t('dashboard.games.configs.editHint') }}</p>
    <div class="grid gap-4 sm:grid-cols-2">
      <Field v-for="field in limitFieldsFor(config.gameType)" :key="field">
        <FieldLabel :for="`game-${field}`">
          {{ $t(`dashboard.games.configs.fields.${field}`) }}
          <FieldInfo v-if="hasStandardValue(field)">
            <span :data-game-standard="field">
              {{ $t('dashboard.games.configs.standardHint') }}
            </span>
          </FieldInfo>
        </FieldLabel>
        <NumberInput
          :id="`game-${field}`"
          v-model="form[field]"
          :data-game-field="field"
          as-text
          optional
          :min="0"
          :step="stepOf(field)"
        />
      </Field>
      <Field>
        <FieldLabel for="game-cooldownSeconds">
          {{ $t('dashboard.games.configs.fields.cooldownSeconds') }}
        </FieldLabel>
        <DurationInput
          id="game-cooldownSeconds"
          v-model="form.cooldownSeconds"
          data-game-field="cooldownSeconds"
        />
      </Field>
      <Field>
        <FieldLabel for="game-permission">
          {{ $t('dashboard.games.configs.fields.permission') }}
        </FieldLabel>
        <Select v-model="form.permission" :disabled="!can('economy:games:write')">
          <SelectTrigger id="game-permission" data-game-permission class="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem v-for="standing in gameStandings" :key="standing" :value="standing">
              {{ $t(`dashboard.games.configs.standings.${standing}`) }}
            </SelectItem>
          </SelectContent>
        </Select>
      </Field>
    </div>
    <p v-if="floorSeconds > 0" class="text-sm text-muted-foreground" data-game-cooldown-floor>
      {{ $t('dashboard.games.configs.floorStays', { seconds: floorSeconds }) }}
    </p>
  </ResourceEditor>
</template>
