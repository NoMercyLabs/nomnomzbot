<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The consents you gave: one row each, on while granted. Turning one off withdraws it and the row stays listed,
// so it can be given again.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChangeConsent, useConsents, type ConsentRecord } from '@/api/yourData';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';
import { humanize } from '@/lib/text';

const { t, te } = useI18n();
const consents = useConsents();
const change = useChangeConsent();

const state = usePanelState(consents, (rows) =>
  rows.length === 0);
const rows = computed(() => consents.data.value ?? []);
const failure = ref<string | undefined>(undefined);

function label(record: ConsentRecord): string {
  const path = `dashboard.settings.yourData.consents.type.${record.consentType}`;

  return te(path)
    ? t(path)
    : humanize(record.consentType);
}

function basis(record: ConsentRecord): string {
  const path = `dashboard.settings.yourData.consents.basisName.${record.lawfulBasis}`;
  const name = te(path)
    ? t(path)
    : humanize(record.lawfulBasis);

  return t('dashboard.settings.yourData.consents.basis', { basis: name });
}

async function flip(record: ConsentRecord): Promise<void> {
  failure.value = undefined;

  try {
    await change.mutateAsync({ record, granted: record.status !== 'granted' });
  } catch (error) {
    failure.value = errorText(error, t);
  }
}
</script>

<template>
  <PanelCard
    data-panel="consents"
    :title="$t('dashboard.settings.yourData.consents.title')"
    :description="$t('dashboard.settings.yourData.consents.description')"
    :state="state"
    :empty-text="$t('dashboard.settings.yourData.consents.empty')"
    :error-text="$t('dashboard.settings.yourData.consents.loadFailed')"
    :error="consents.error.value"
    @retry="consents.refetch()"
  >
    <RowGroup>
      <SettingRow
        v-for="record in rows"
        :key="record.id"
        :data-consent="record.consentType"
        :title="label(record)"
        :description="basis(record)"
        :model-value="record.status === 'granted'"
        :disabled="change.isPending.value"
        @update:model-value="flip(record)"
      />
    </RowGroup>
    <InlineNotice v-if="failure" tone="error" compact class="px-(--row-pad-x) py-3">{{ failure }}</InlineNotice>
  </PanelCard>
</template>
