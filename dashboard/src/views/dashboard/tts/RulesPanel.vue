<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The rules of the channel voice: the follow-the-platform switch, who may speak, the bot and profanity filters and the bits gate.
// Each switch saves at once; the bits box saves when it loses focus or Enter is pressed.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import ActionRow from '@/components/layout/ActionRow.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useNumberField } from '@/composables/useNumberField';
import { useRefusalLines } from '@/composables/useRefusalLines';
import { Field, FieldError } from '@/components/ui/field';
import { useTtsConfig } from '@/api/tts';
import { useSetTtsRules, useTtsDefaults, type TtsRulesChange } from '@/api/ttsRules';

import TtsResetFooter from './TtsResetFooter.vue';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const config = useTtsConfig(channelId);
const defaults = useTtsDefaults(channelId);
const save = useSetTtsRules(channelId);

const { refuse, clear, linesFor } = useRefusalLines('dashboard');

const stored = computed(() => config.data.value ?? null);

const state = computed<PanelState>(() => {
  if (config.isError.value)
    return 'error';

  return config.isPending.value
    ? 'loading'
    : 'ready';
});

// The bot's own default, shown beside the title, so a streamer sees what a reset returns to.
function switchHint(standard: boolean | undefined): string {
  if (standard === undefined)
    return '';

  return t(standard
    ? 'dashboard.tts.defaultHint.on'
    : 'dashboard.tts.defaultHint.off');
}

const bitsHint = computed<string>(() => {
  const standard = defaults.data.value;

  return standard
    ? t('dashboard.tts.defaultHint.value', { value: String(standard.minBitsToTts ?? 0) })
    : '';
});

function change(rules: TtsRulesChange): void {
  save.mutate(rules);
}

const bits = useNumberField({
  stored: () => Number(stored.value?.minBitsToTts ?? 0),
  fewest: 0,
  most: () => undefined,
  commit: (next) => {
    clear();
    save.mutate({ minBitsToTts: next }, { onError: refuse });
  },
});
</script>

<template>
  <PanelCard
    data-view="tts-rules"
    pad
    :title="$t('dashboard.tts.rules.title')"
    :description="$t('dashboard.tts.rules.description')"
    :state="state"
    :error-text="$t('dashboard.tts.settings.error')"
    :error="config.error.value"
    @retry="config.refetch()"
  >
    <RowGroup v-if="stored">
      <SettingRow
        :model-value="stored.followsPlatformDefaultVoice"
        :disabled="!can('tts:config:write')"
        :title="$t('dashboard.tts.rules.follow.title')"
        :description="$t('dashboard.tts.rules.follow.description')"
        :hint="switchHint(defaults.data.value?.followsPlatformDefaultVoice)"
        @update:model-value="change({ followPlatformDefaultVoice: $event })"
      />
      <SettingRow
        :model-value="stored.readUsernames"
        :disabled="!can('tts:config:write')"
        :title="$t('dashboard.tts.rules.readUsernames.title')"
        :description="$t('dashboard.tts.rules.readUsernames.description')"
        :hint="switchHint(defaults.data.value?.readUsernames)"
        @update:model-value="change({ readUsernames: $event })"
      />
      <SettingRow
        :model-value="stored.modApprovalRequired"
        :disabled="!can('tts:config:write')"
        :title="$t('dashboard.tts.rules.modApproval.title')"
        :description="$t('dashboard.tts.rules.modApproval.description')"
        :hint="switchHint(defaults.data.value?.modApprovalRequired)"
        @update:model-value="change({ modApprovalRequired: $event })"
      />
      <SettingRow
        :model-value="stored.viewerVoiceSelfServiceEnabled"
        :disabled="!can('tts:config:write')"
        :title="$t('dashboard.tts.rules.selfService.title')"
        :description="$t('dashboard.tts.rules.selfService.description')"
        :hint="switchHint(defaults.data.value?.viewerVoiceSelfServiceEnabled)"
        @update:model-value="change({ viewerVoiceSelfServiceEnabled: $event })"
      />
      <SettingRow
        :model-value="stored.profanityCensorEnabled"
        :disabled="!can('tts:config:write')"
        :title="$t('dashboard.tts.speaking.censor.title')"
        :description="$t('dashboard.tts.speaking.censor.description')"
        :hint="switchHint(defaults.data.value?.profanityCensorEnabled)"
        @update:model-value="change({ profanityCensorEnabled: $event })"
      />
      <ActionRow
        :title="$t('dashboard.tts.rules.minBits.title')"
        :description="$t('dashboard.tts.rules.minBits.description')"
        :hint="bitsHint"
      >
        <Field class="contents">
          <NumberInput
            v-model="bits.text.value"
            as-text
            optional
            :min="0"
            class="w-24"
            :disabled="!can('tts:config:write')"
            :aria-label="$t('dashboard.tts.rules.minBits.title')"
            @blur="bits.save"
            @keydown.enter="bits.save"
          />
        </Field>
        <FieldError v-for="line in linesFor('minBitsToTts')" :key="line" data-problem="minBitsToTts">
          {{ line }}
        </FieldError>
      </ActionRow>
    </RowGroup>

    <template v-if="can('tts:config:write')" #footer>
      <TtsResetFooter />
    </template>
  </PanelCard>
</template>
