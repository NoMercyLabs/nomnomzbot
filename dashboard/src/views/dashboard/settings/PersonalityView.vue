<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The voice the built-in commands answer in. The bot lists the tones it accepts; a pick is saved at once
// and shows at once, and it rolls back with a message in the error inbox when the bot refuses it.
import type { AcceptableValue } from 'reka-ui';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { usePersonality, useSetPersonality } from '@/api/personalitySettings';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { FieldLabel } from '@/components/ui/field';
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { humanize } from '@/lib/text';

interface ToneChoice {
  value: string;
  label: string;
  description: string | null;
}

const { t, te } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const personality = usePersonality(channelId);
const save = useSetPersonality(channelId);
const state = usePanelState(personality);

// A tone this dashboard has no words for yet still shows, under its own token, so it can be picked.
const choices = computed<ToneChoice[]>(
  () => (personality.data.value?.available ?? []).map((value) => ({
    value,
    label: te(`dashboard.settings.personality.tones.${value}.title`)
      ? t(`dashboard.settings.personality.tones.${value}.title`)
      : humanize(value),
    description: te(`dashboard.settings.personality.tones.${value}.description`)
      ? t(`dashboard.settings.personality.tones.${value}.description`)
      : null,
  })),
);

// The bot lists its default tone first (PersonalityTone.All), so the reset picks that one.
const defaultTone = computed<string | undefined>(() => personality.data.value?.available[0]);
const atDefault = computed<boolean>(
  () => personality.data.value?.personality === defaultTone.value,
);

function resetToDefault(): void {
  if (defaultTone.value !== undefined && !atDefault.value) {
    save.mutate(defaultTone.value);
  }
}

function pick(value: AcceptableValue): void {
  if (typeof value === 'string' && value !== personality.data.value?.personality) {
    save.mutate(value);
  }
}
</script>

<template>
  <PanelCard
    data-view="personality"
    class="shrink-0"
    pad
    :state="state"
    :title="$t('dashboard.settings.personality.title')"
    :description="$t('dashboard.settings.personality.description')"
    :error-text="$t('dashboard.settings.personality.error')"
    :error="personality.error.value"
    @retry="personality.refetch()"
  >
    <RadioGroup
      class="gap-0"
      :disabled="!can('setup:write')"
      :model-value="personality.data.value?.personality"
      :aria-label="$t('dashboard.settings.personality.title')"
      @update:model-value="pick"
    >
      <RowGroup>
        <FieldLabel
          v-for="choice in choices"
          :key="choice.value"
          :data-tone="choice.value"
          class="min-h-11 w-full cursor-pointer items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-2 font-normal hover:bg-foreground/5"
        >
          <RadioGroupItem :value="choice.value" />
          <span class="min-w-0 flex-1">
            <span class="block text-sm font-medium">{{ choice.label }}</span>
            <span v-if="choice.description" class="block text-sm text-muted-foreground">{{
              choice.description
            }}</span>
          </span>
        </FieldLabel>
      </RowGroup>
    </RadioGroup>
    <template #footer>
      <span class="text-sm text-muted-foreground">{{
        $t('dashboard.settings.personality.footer')
      }}</span>
      <Button
        v-if="can('setup:write')"
        variant="ghost"
        size="sm"
        data-action="reset-defaults"
        :loading="save.isPending.value && save.variables.value === defaultTone"
        :disabled="save.isPending.value"
        :disabled-reason="atDefault ? $t('common.off.atDefaults') : undefined"
        @click="resetToDefault"
      >
        {{ $t("common.resetToDefaults") }}
      </Button>
    </template>
  </PanelCard>
</template>
