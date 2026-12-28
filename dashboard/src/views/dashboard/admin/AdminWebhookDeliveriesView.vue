<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The cross-channel outbound webhook log: every attempt, newest first, paged. A replay adds a new attempt row.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import {
  useAdminWebhookDeliveries,
  useAdminWebhookReplay,
  type AdminPageParams,
  type AdminWebhookDelivery,
} from '@/api/adminActivity';
import { ApiError } from '@/api/errors';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { usePanelState } from '@/composables/usePanelState';
import { useQuestion } from '@/composables/useQuestion';
import { useEventName } from '@/views/dashboard/event-responses/components/useEventName';

import AdminCollectionPage from './components/AdminCollectionPage.vue';
import WebhookDeliveriesTable from './components/WebhookDeliveriesTable.vue';

const PAGE_SIZE: number = 25;

const { t } = useI18n();
const eventName = useEventName();

const page = ref(1);

const params = computed(() =>
  ({ page: page.value, take: PAGE_SIZE }) as const satisfies AdminPageParams);

const log = useAdminWebhookDeliveries(params);
const replay = useAdminWebhookReplay();

const rows = computed<AdminWebhookDelivery[]>(() => log.data.value?.data ?? []);
const total = computed(() => Number(log.data.value?.total ?? 0));
const pages = computed(() => Math.max(1, Math.ceil(total.value / PAGE_SIZE)));

const panelState = usePanelState(log, (data) =>
  (data.data?.length ?? 0) === 0);
const listError = computed<string>(() =>
  log.error.value instanceof ApiError && log.error.value.status === 403
    ? t('dashboard.admin.webhookDeliveries.list.forbidden')
    : t('dashboard.admin.webhookDeliveries.list.error'),
);

const count = computed<string | undefined>(() =>
  log.data.value
    ? t('dashboard.admin.webhookDeliveries.count', { count: total.value })
    : undefined);

const { subject: replaying, asking, ask } = useQuestion<AdminWebhookDelivery>();

const question = computed<string>(() =>
  t('dashboard.admin.webhookDeliveries.replayTitle', {
    event: replaying.value
      ? eventName(replaying.value.eventType)
      : '',
    endpoint: replaying.value?.endpointName ?? '',
  }));

// A refusal shows in the question, which stays open.
function confirmReplay(): void {
  if (replaying.value === null) return;

  replay.mutate(Number(replaying.value.id), {
    onSuccess: () => {
      asking.value = false;
      toast.success(t('dashboard.admin.webhookDeliveries.replayed'));
    },
  });
}
</script>

<template>
  <AdminCollectionPage
    :title="$t('dashboard.admin.webhookDeliveries.title')"
    :count="count"
    :page="page"
    :pages="pages"
    :state="panelState"
    :error="log.error.value"
    :list-title="$t('dashboard.admin.webhookDeliveries.list.title')"
    :description="$t('dashboard.admin.webhookDeliveries.list.newestFirst')"
    :empty-title="$t('dashboard.admin.webhookDeliveries.list.emptyTitle')"
    :empty-text="$t('dashboard.admin.webhookDeliveries.list.empty')"
    :error-text="listError"
    @previous="page -= 1"
    @next="page += 1"
    @retry="log.refetch()"
  >
    <WebhookDeliveriesTable
      :rows="rows"
      :replaying="replay.isPending.value"
      @replay="ask"
    />
  </AdminCollectionPage>
  <ConfirmDialog
    v-model:open="asking"
    tone="default"
    :title="question"
    :consequences="[$t('dashboard.admin.webhookDeliveries.replayConsequence')]"
    :action="$t('dashboard.admin.webhookDeliveries.replayAction')"
    :pending="replay.isPending.value"
    @confirm="confirmReplay"
  />
</template>
