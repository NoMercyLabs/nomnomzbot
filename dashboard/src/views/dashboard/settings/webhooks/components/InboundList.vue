<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The inbound webhooks: each is a link an outside provider posts to.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDeleteInboundWebhook,
  useInboundWebhooks,
  useSetInboundWebhookEnabled,
  type InboundWebhook,
} from '@/api/webhooks';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import type { InboundSort } from '../inboundForm';
import InboundCreateDialog from './InboundCreateDialog.vue';
import InboundEditor from './InboundEditor.vue';

defineProps<{ sort: ListSortWithControl<InboundSort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t, n } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const webhooks = useInboundWebhooks(channelId);
const setEnabled = useSetInboundWebhookEnabled(channelId);
const remove = useDeleteInboundWebhook(channelId);
const state = usePanelState(webhooks, (rows) =>
  rows.length === 0);
const actionError = ref<string | undefined>(undefined);

function detailOf(row: InboundWebhook): string {
  const count = Number(row.receiveCount);

  return `${row.adapter} · ${t('dashboard.settings.webhooks.inbound.calls', { count, shown: n(count) })}`;
}

function receivedAt(row: InboundWebhook): number {
  return row.lastReceivedAt
    ? Date.parse(row.lastReceivedAt)
    : 0;
}

function onError(failure: Error): void {
  actionError.value = errorText(failure, t);
}

function flip(row: InboundWebhook): void {
  actionError.value = undefined;
  setEnabled.mutate({ id: row.id, isEnabled: !row.isEnabled }, { onError });
}

function removeWebhook(row: InboundWebhook, close: () => void): void {
  actionError.value = undefined;
  close();
  remove.mutate(row.id, { onError });
}
</script>

<template>
  <ResourceList
    words="dashboard.settings.webhooks.inbound"
    pane-key="inbound"
    :rows="webhooks.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.name"
    :detail-of="detailOf"
    :number-of="receivedAt"
    :action-error="actionError"
    :is-off="(row) => !row.isEnabled && can('webhooks:inbound:write')"
    :can-create="can('webhooks:inbound:write')"
    @create="adding = true"
    :error="webhooks.error.value"
    @retry="webhooks.refetch()"
  >
    <template #trailing="{ row }">
      <GatedSwitch
        action="webhooks:inbound:write"
        :model-value="row.isEnabled"
        :disabled="setEnabled.isPending.value"
        :aria-label="$t('dashboard.settings.webhooks.inbound.toggle', { name: row.name })"
        @update:model-value="flip(row)"
      />
    </template>
    <template #editor="{ row, close }">
      <InboundEditor :key="row.id" :endpoint="row" @remove="removeWebhook(row, close)" />
    </template>
  </ResourceList>
  <InboundCreateDialog v-if="can('webhooks:inbound:write')" v-model:open="adding" />
</template>
