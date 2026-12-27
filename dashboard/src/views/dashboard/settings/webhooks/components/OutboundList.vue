<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The outbound webhooks: each posts the channel's events to an outside address.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDeleteOutboundWebhook,
  useOutboundWebhooks,
  useSaveOutboundWebhook,
  type OutboundWebhook,
} from '@/api/webhooks';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import { outboundDraft, outboundForm, type OutboundSort } from '../outboundForm';
import OutboundCreateDialog from './OutboundCreateDialog.vue';
import OutboundEditor from './OutboundEditor.vue';
import SigningSecretDialog from './SigningSecretDialog.vue';

defineProps<{ sort: ListSortWithControl<OutboundSort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const webhooks = useOutboundWebhooks(channelId);
const save = useSaveOutboundWebhook(channelId);
const remove = useDeleteOutboundWebhook(channelId);
const state = usePanelState(webhooks, (rows) =>
  rows.length === 0);

const actionError = ref<string | undefined>(undefined);
const revealedSecret = ref<string | null>(null);

function detailOf(row: OutboundWebhook): string {
  const count = row.subscribedEventTypes.length;

  return `${row.fqdn}${row.path ?? ''} · ${t('dashboard.settings.webhooks.outbound.events', { count })}`;
}

function deliveredAt(row: OutboundWebhook): number {
  return row.lastDeliveryAt
    ? Date.parse(row.lastDeliveryAt)
    : 0;
}

function onError(failure: Error): void {
  actionError.value = errorText(failure, t);
}

function flip(row: OutboundWebhook): void {
  const draft = outboundDraft(outboundForm(row), row, !row.isEnabled);

  actionError.value = undefined;
  save.mutate({ id: row.id, draft }, { onError });
}

function removeWebhook(row: OutboundWebhook, close: () => void): void {
  actionError.value = undefined;
  close();
  remove.mutate(row.id, { onError });
}
</script>

<template>
  <ResourceList
    words="dashboard.settings.webhooks.outbound"
    pane-key="outbound"
    :rows="webhooks.data.value ?? []"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(row) => row.name"
    :detail-of="detailOf"
    :number-of="deliveredAt"
    :action-error="actionError"
    :is-off="(row) => !row.isEnabled && !row.disabledAt && can('webhooks:outbound:write')"
    :can-create="can('webhooks:outbound:write')"
    @create="adding = true"
    :error="webhooks.error.value"
    @retry="webhooks.refetch()"
  >
    <template #end="{ row }">
      <StatusBadge
        v-if="row.disabledAt"
        data-switched-off-badge
        tone="bad"
        :label="$t('dashboard.settings.webhooks.outbound.switchedOff')"
      />
    </template>
    <template #trailing="{ row }">
      <GatedSwitch
        action="webhooks:outbound:write"
        :model-value="row.isEnabled"
        :disabled="save.isPending.value"
        :aria-label="$t('dashboard.settings.webhooks.outbound.toggle', { name: row.name })"
        @update:model-value="flip(row)"
      />
    </template>
    <template #editor="{ row, close }">
      <OutboundEditor
        :key="row.id"
        :endpoint="row"
        @secret="revealedSecret = $event"
        @remove="removeWebhook(row, close)"
      />
    </template>
  </ResourceList>
  <OutboundCreateDialog
    v-if="can('webhooks:outbound:write')"
    v-model:open="adding"
    @secret="revealedSecret = $event"
  />
  <SigningSecretDialog :secret="revealedSecret" @done="revealedSecret = null" />
</template>
