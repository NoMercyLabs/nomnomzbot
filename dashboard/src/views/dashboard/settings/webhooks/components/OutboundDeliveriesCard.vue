<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The delivery log of one outbound webhook, newest first: the event, the attempt, the answer code, how long
// it took and the error. A person who may write can send a delivery again.
import ArrowRefresh from '~icons/nnz/arrow-refresh-horizontal';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useOutboundDeliveries,
  useRetryOutboundDelivery,
  type OutboundWebhook,
} from '@/api/webhooks';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';
import { useWordsFor } from '@/composables/useWordsFor';
import { lookup } from '@/lib/array';
import { errorText } from '@/lib/errors';
import { DASH } from '@/lib/text';
import { useEventName } from '@/views/dashboard/event-responses/components/useEventName';

const props = defineProps<{ endpoint: OutboundWebhook }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const time = useTime();
const eventName = useEventName();
const statusWords = useWordsFor('dashboard.settings.webhooks.deliveries.status');
// Waiting is quiet, a delivered call is fine, a failed or abandoned one needs a look.
const deliveryTone = {
  pending: 'off',
  delivered: 'ok',
  failed: 'bad',
  deadletter: 'bad',
} as const satisfies Record<string, StatusTone>;
const deliveries = useOutboundDeliveries(channelId, () => props.endpoint.id);
const retry = useRetryOutboundDelivery(channelId);
const state = usePanelState(deliveries, (rows) =>
  rows.length === 0);
const rows = computed(() => deliveries.data.value ?? []);
const failure = ref<string | undefined>(undefined);

function isRetrying(deliveryId: number | string): boolean {
  return retry.isPending.value && retry.variables.value?.deliveryId === Number(deliveryId);
}

async function again(deliveryId: number | string): Promise<void> {
  failure.value = undefined;

  try {
    await retry.mutateAsync({ endpointId: props.endpoint.id, deliveryId: Number(deliveryId) });
    await deliveries.refetch();
  } catch (problem) {
    failure.value = errorText(problem, t);
  }
}
</script>

<template>
  <PanelCard
    bare
    data-panel="webhook-deliveries"
    :title="$t('dashboard.settings.webhooks.deliveries.title')"
    :state="state"
    :empty-text="$t('dashboard.settings.webhooks.deliveries.empty')"
    :error-text="$t('dashboard.settings.webhooks.deliveries.loadFailed')"
    :error="deliveries.error.value"
    @retry="deliveries.refetch()"
  >
    <RowGroup>
      <div
        v-for="delivery in rows"
        :key="String(delivery.id)"
        :data-delivery="String(delivery.id)"
        class="flex min-h-11 flex-wrap items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-2"
      >
        <div class="min-w-0 flex-1">
          <span class="flex flex-wrap items-center gap-2">
            <span class="text-sm font-medium wrap-break-word">{{ eventName(delivery.eventType) }}</span>
            <StatusBadge :tone="lookup(deliveryTone, delivery.status) ?? 'off'" :label="statusWords(delivery.status)" />
          </span>
          <span class="block text-sm text-muted-foreground">
            {{
              $t("dashboard.settings.webhooks.deliveries.line", {
                code: delivery.responseCode ?? DASH,
                attempt: Number(delivery.attempt),
                ms: delivery.durationMs ?? DASH,
                when: time.dateTime(delivery.createdAt),
              })
            }}
          </span>
          <InlineNotice
            v-if="delivery.error"
            tone="error"
            compact
            role="status"
            data-delivery-error
            class="wrap-break-word"
          >
            {{ delivery.error }}
          </InlineNotice>
        </div>
        <Button
          v-if="can('webhooks:outbound:write')"
          variant="ghost"
          size="icon"
          data-delivery-retry
          :loading="isRetrying(delivery.id)"
          :disabled="retry.isPending.value"
          :aria-label="$t('dashboard.settings.webhooks.deliveries.retry')"
          @click="again(delivery.id)"
        >
          <ArrowRefresh class="size-5" />
        </Button>
      </div>
    </RowGroup>
    <InlineNotice v-if="failure" tone="error" compact class="px-3 pt-2">{{ failure }}</InlineNotice>
  </PanelCard>
</template>
