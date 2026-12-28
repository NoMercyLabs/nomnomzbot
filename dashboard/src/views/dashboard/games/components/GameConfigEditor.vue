<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open mini-game beside the list: the limits it reads, its own round settings, cooldown and who can play.
// The category is read-only: a gambling game keeps the server's cooldown floor, whatever the owner types.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useSaveGameConfig,
  useSetGameEnabled,
  type GameConfig,
  type GameSetting,
} from '@/api/games';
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
import { humanize } from '@/lib/text';
import { typedLength } from '@/lib/time';

import {
  configOf,
  formOfConfig,
  hasStandardValue,
  limitFieldsFor,
  maximumOf,
  stepOf,
  type GameConfigForm,
} from '../gameConfigForm';

const props = defineProps<{ config: GameConfig; name: string }>();

const { t, te, locale } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveGameConfig(channelId);
const setEnabled = useSetGameEnabled(channelId);

const floorSeconds = computed(() => Number(props.config.cooldownFloorSeconds));

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm<GameConfigForm>({
  saved: () => formOfConfig(props.config),
  send: (draft) => save.mutateAsync(configOf(draft, props.config)),
});

const betOrderProblem = computed<string | undefined>(() => {
  const { minBet, maxBet } = form.value;
  const bothSet = String(minBet) !== '' && String(maxBet) !== '';

  return bothSet && Number(minBet) > Number(maxBet)
    ? t('dashboard.games.configs.betOrder')
    : undefined;
});

const hasTimes = computed(() =>
  props.config.settings.some((setting) => setting.isSeconds));

function settingName(key: string): string {
  const words = `dashboard.games.configs.settings.${key}`;

  return te(words)
    ? t(words)
    : humanize(key);
}

// An empty box means the default, so the default is what the empty box shows.
function defaultText(setting: GameSetting): string {
  return setting.isSeconds
    ? typedLength(Number(setting.default), locale.value)
    : String(setting.default);
}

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
      <Field
        v-for="field in limitFieldsFor(config.gameType)"
        :key="field"
        :error="field === 'maxBet' ? betOrderProblem : undefined"
      >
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
          :max="maximumOf(field)"
          :step="stepOf(field)"
        />
      </Field>
      <Field v-for="setting in config.settings" :key="setting.key">
        <FieldLabel :for="`game-${setting.key}`">{{ settingName(setting.key) }}</FieldLabel>
        <DurationInput
          v-if="setting.isSeconds"
          :id="`game-${setting.key}`"
          :model-value="form.seconds[setting.key] ?? Number.NaN"
          :data-game-field="setting.key"
          :placeholder="defaultText(setting)"
          :min="Number(setting.minimum)"
          :max="Number(setting.maximum)"
          bare="seconds"
          optional
          @update:model-value="(seconds) => (form.seconds[setting.key] = seconds)"
        />
        <NumberInput
          v-else
          :id="`game-${setting.key}`"
          :model-value="form.numbers[setting.key] ?? ''"
          :data-game-field="setting.key"
          :placeholder="defaultText(setting)"
          :min="Number(setting.minimum)"
          :max="Number(setting.maximum)"
          :step="0.1"
          as-text
          optional
          @update:model-value="(typed) => (form.numbers[setting.key] = typed)"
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
          :min="0"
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
    <p v-if="hasTimes" class="text-sm text-muted-foreground" data-game-next-round>
      {{ $t('dashboard.games.configs.nextRound') }}
    </p>
    <p v-if="floorSeconds > 0" class="text-sm text-muted-foreground" data-game-cooldown-floor>
      {{ $t('dashboard.games.configs.floorStays', { seconds: floorSeconds }) }}
    </p>
  </ResourceEditor>
</template>
