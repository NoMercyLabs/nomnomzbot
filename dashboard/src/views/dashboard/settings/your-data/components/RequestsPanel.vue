<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Your requests so far (export, erasure, opt-out), newest first, each with where it stands.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useDataRequests, type DataRequest } from '@/api/yourData';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { usePanelState } from '@/composables/usePanelState';
import { lookup } from '@/lib/array';
import { humanize } from '@/lib/text';
import { shortDate } from '@/lib/time';

const { t, te, locale } = useI18n();
const requests = useDataRequests();

const state = usePanelState(requests, (rows) =>
  rows.length === 0);
const rows = computed(() => requests.data.value ?? []);

const tones = {
  completed: 'ok',
  failed: 'bad',
} as const satisfies Record<string, StatusTone>;

function tone(status: string): StatusTone {
  return lookup(tones, status) ?? 'off';
}

function word(group: string, key: string): string {
  const path = `dashboard.settings.yourData.requests.${group}.${key}`;

  return te(path)
    ? t(path)
    : humanize(key);
}

function requestMeta(request: DataRequest): string {
  return t('dashboard.settings.yourData.requests.meta', {
    date: shortDate(request.requestedAt, locale.value),
    scope: word('scope', request.scope),
  });
}
</script>

<template>
  <PanelCard
    data-panel="requests"
    :title="$t('dashboard.settings.yourData.requests.title')"
    :description="$t('dashboard.settings.yourData.requests.description')"
    :state="state"
    :empty-text="$t('dashboard.settings.yourData.requests.empty')"
    :error-text="$t('dashboard.settings.yourData.requests.loadFailed')"
    :error="requests.error.value"
    @retry="requests.refetch()"
  >
    <RowGroup>
      <div v-for="request in rows" :key="request.id" :data-request="request.id">
        <SummaryRow :title="word('type', request.requestType)" :detail="requestMeta(request)">
          <template v-if="request.failureReason" #meta>
            <span data-failure class="text-destructive">{{ request.failureReason }}</span>
          </template>
          <template #trailing>
            <StatusBadge :tone="tone(request.status)" :label="word('status', request.status)" />
          </template>
        </SummaryRow>
      </div>
    </RowGroup>
  </PanelCard>
</template>
