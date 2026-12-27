<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the bot accepts. Edits stay in a draft until Save; Discard drops the draft without a request.
// A read that lands while somebody types updates only the fields they did not change.
// The bot has no partial update, so Save sends the whole config.
import type { UseQueryReturnType } from '@tanstack/vue-query';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useCurrencyConfig } from '@/api/economy';
import { useSaveMediaShareConfig, type MediaShareConfig } from '@/api/mediaShare';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { FieldError } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useOffReason } from '@/composables/useOffReason';
import { usePanelState } from '@/composables/usePanelState';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { readSubOnly, writeSubOnly } from '@/lib/eligibility';
import { errorText } from '@/lib/errors';

const props = defineProps<{
  query: UseQueryReturnType<MediaShareConfig | null, Error>;
  channelId: string | null;
}>();

const { t } = useI18n();
const { can } = useCan();
const { saveOff } = useOffReason();
const save = useSaveMediaShareConfig(() => props.channelId);
const state = usePanelState(
  props.query,
  (config: MediaShareConfig | null): boolean => config === null,
);

const switches = ['isEnabled', 'requireApproval', 'allowTwitchClips', 'allowYouTube'] as const;
const numbers = [
  'maxDurationSeconds',
  'entryCost',
  'maxQueueLength',
  'perUserCooldownSeconds',
] as const;

// The lowest value the bot takes per field; a cost of 0 is free and a wait of 0 is no wait.
const minimums = {
  maxDurationSeconds: 1,
  entryCost: 0,
  maxQueueLength: 1,
  perUserCooldownSeconds: 0,
} as const satisfies Record<(typeof numbers)[number], number>;

function tooLowIn(form: MediaShareConfig | null, key: (typeof numbers)[number]): boolean {
  const value = Number(form?.[key] ?? 0);

  return !Number.isInteger(value) || value < minimums[key];
}

const { draft, dirty, submit, discard } = useSettingsDraft<MediaShareConfig | null>({
  saved: () => props.query.data.value ?? null,
  writable: () => can('media:write'),
  canSend: (form) => numbers.every((key) => !tooLowIn(form, key)),
  send: async (form) => {
    await save.mutateAsync(form);
  },
  refused: (error) => toast.error(errorText(error, t)),
});

// A price needs a currency: the bot refuses a new one, and refuses shares, while it is off.
const currency = useCurrencyConfig(() =>
  props.channelId);

const priceWithoutCurrency = computed<boolean>(() =>
  Number(draft.value?.entryCost ?? 0) > 0 &&
  currency.data.value !== undefined &&
  currency.data.value?.isEnabled !== true);

function tooLow(key: (typeof numbers)[number]): boolean {
  return tooLowIn(draft.value, key);
}

const invalid = computed<boolean>(() => numbers.some(tooLow));

// The one rule the bot enforces is subscribers only; the rest of the stored rules stay as they are.
const subOnly = computed<boolean>({
  get: (): boolean => readSubOnly(draft.value?.eligibilityJson),
  set: (value: boolean): void => {
    if (draft.value === null) return;

    draft.value.eligibilityJson = writeSubOnly(draft.value.eligibilityJson, value);
  },
});

function setNumber(key: (typeof numbers)[number], value: string | number): void {
  if (draft.value === null) return;

  draft.value[key] = Number(value);
}
</script>

<template>
  <PanelCard
    :title="$t('dashboard.mediaShare.config.title')"
    :state="state"
    :error-text="$t('dashboard.mediaShare.config.error')"
    :error="query.error.value"
    @retry="query.refetch()"
  >
    <div v-if="draft" data-media-share-settings class="flex flex-col gap-3">
      <RowGroup>
        <SettingRow
          v-for="key in switches"
          :key="key"
          v-model="draft[key]"
          :disabled="!can('media:write')"
          :title="$t(`dashboard.mediaShare.config.${key}`)"
        />
        <SettingRow
          v-model="subOnly"
          data-field="subOnly"
          :disabled="!can('media:write')"
          :title="$t('dashboard.mediaShare.config.subOnly')"
          :description="$t('dashboard.mediaShare.config.subOnlyHelp')"
        />
      </RowGroup>
      <RowGroup>
        <div v-for="key in numbers" :key="key">
          <label class="contents">
            <SummaryRow :title="$t(`dashboard.mediaShare.config.${key}`)">
              <template #end>
                <Input
                  type="number"
                  :min="minimums[key]"
                  class="w-28"
                  :disabled="!can('media:write')"
                  :model-value="draft[key] ?? 0"
                  :data-field="key"
                  :aria-invalid="tooLow(key) ? 'true' : undefined"
                  @update:model-value="setNumber(key, $event)"
                />
              </template>
            </SummaryRow>
          </label>
          <FieldError v-if="tooLow(key)" :data-field-error="key" class="px-3 pb-2">
            {{ $t("dashboard.mediaShare.config.tooLow", { min: minimums[key] }) }}
          </FieldError>
        </div>
      </RowGroup>
      <InlineNotice
        v-if="priceWithoutCurrency"
        data-media-share-currency-off
        tone="warning"
      >
        {{ $t("dashboard.mediaShare.config.currencyOff") }}
      </InlineNotice>
    </div>
    <template v-if="draft && can('media:write')" #footer>
      <div class="flex w-full justify-end gap-2">
        <Button variant="ghost" :disabled-reason="dirty ? undefined : $t('common.off.nothingToUndo')" data-action="discard" @click="discard">
          {{ $t("dashboard.mediaShare.config.discard") }}
        </Button>
        <Button
          :variant="dirty ? 'default' : 'outline'"
          :loading="save.isPending.value"
          :disabled-reason="saveOff({ dirty, invalid })"
          data-action="save"
          @click="submit"
        >
          {{ $t("dashboard.mediaShare.config.save") }}
        </Button>
      </div>
    </template>
  </PanelCard>
</template>
