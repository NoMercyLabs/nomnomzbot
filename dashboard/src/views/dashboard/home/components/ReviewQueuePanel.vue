<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { reviewReasonSource, useReviewQueue, type ReviewQueueItem } from '@/api/home';
import { useShieldMode } from '@/api/shield';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useQueueDecision } from '@/composables/useQueueDecision';
import { useTime } from '@/composables/useTime';

import { SHRINK_WHEN_EMPTY } from './shrinkWhenEmpty';

defineProps<{ live: boolean }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const time = useTime();

const queueQuery = useReviewQueue(channelId);
const { data: shieldOn } = useShieldMode(channelId);
const decision = useQueueDecision(channelId);

const queue = computed<ReviewQueueItem[]>(() => queueQuery.data.value ?? []);
const queueState = usePanelState(queueQuery, (items: ReviewQueueItem[]) =>
  items.length === 0);

function sender(item: ReviewQueueItem): string {
  return item.targetUsernameSnapshot ?? t('dashboard.home.queue.unknownSender');
}

// The server sends the hold source as the lower-case enum name (ModerationQueueService).
const REASON_KEYS = {
  automod: 'dashboard.home.queue.reason.automod',
  viewerreport: 'dashboard.home.queue.reason.viewerReport',
  botflag: 'dashboard.home.queue.reason.botFlag',
  chatfilter: 'dashboard.home.queue.reason.chatFilter',
  chatfilterHeld: 'dashboard.home.queue.reason.chatFilterHeld',
  chatfilterFlagged: 'dashboard.home.queue.reason.chatFilterFlagged',
  heatthreshold: 'dashboard.home.queue.reason.heat',
  suspicioususer: 'dashboard.home.queue.reason.suspicious',
  accountagegate: 'dashboard.home.queue.reason.newcomer',
} as const satisfies Record<string, string>;

function reason(item: ReviewQueueItem): string {
  if (item.source === 'automod' && item.autoModCategory) {
    return t('dashboard.home.queue.reason.automodCategory', { category: item.autoModCategory });
  }

  const key = (REASON_KEYS as Record<string, string | undefined>)[reviewReasonSource(item)];

  return t(key ?? 'dashboard.home.queue.reason.other');
}

function heldLine(item: ReviewQueueItem): string {
  return `${reason(item)} · ${time.relative(item.createdAt)}`;
}

function allow(item: ReviewQueueItem): void {
  decision.allow(item.id);
}
</script>

<template>
  <PanelCard
    :class="SHRINK_WHEN_EMPTY"
    :title="t('dashboard.home.queue.title')"
    :description="t('dashboard.home.queue.hint')"
    :tier="live ? 'lead' : 'default'"
    :state="queueState"
    :empty-text="
      live ? t('dashboard.home.queue.emptyLive') : t('dashboard.home.queue.emptyOffline')
    "
    :error-text="t('dashboard.home.queue.error')"
    :error="queueQuery.error.value"
    @retry="queueQuery.refetch()"
  >
    <template #actions>
      <StatusBadge v-if="shieldOn && can('moderation:shieldmode:read')" tone="live" :label="t('dashboard.home.queue.shieldOn')" />
      <span class="text-sm text-muted-foreground">
        {{ t('dashboard.home.queue.waiting', { count: queue.length }) }}
      </span>
    </template>
    <RowGroup>
      <!-- list-order: a moderation queue keeps the order the server holds it in, first held first -->
      <div v-for="item in queue" :key="item.id" data-queue-item>
        <SummaryRow
          :title="sender(item)"
          :detail="item.messageContentSnapshot ?? ''"
          :meta="heldLine(item)"
        >
          <template v-if="can('moderation:queue:resolve')" #trailing>
            <div data-queue-actions class="flex items-center gap-2">
              <Button variant="outline" size="sm" @click.stop="allow(item)">
                {{ t('dashboard.home.queue.allow') }}
              </Button>
              <InlineFlow
                kind="apply"
                right
                :label="t('dashboard.home.queue.review', { name: sender(item) })"
                :result="t('dashboard.home.queue.denied')"
                :action="() => decision.holdDeny(item.id)"
                :revert="() => decision.cancelDeny(item.id)"
              >
                <Button variant="destructive" size="sm">
                  {{ t('dashboard.home.queue.deny') }}
                </Button>
              </InlineFlow>
            </div>
          </template>
        </SummaryRow>
      </div>
    </RowGroup>
  </PanelCard>
</template>
