<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One channel: a verdict (locked out, working or how many need attention), what to do about it, and the
// per-topic detail behind a toggle. A channel with no topic says so and is never shown as healthy.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type {
  AdminEventSubTenantHealth,
  AdminEventSubTopicHealth,
} from '@/api/adminActivity';
import DateTime from '@/components/layout/DateTime.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { humanize } from '@/lib/text';
import ChevronDown from '~icons/nnz/chevron-down';

type Lockout = {
  key: string;
  label: string;
  step: string;
};

const props = defineProps<{ tenant: AdminEventSubTenantHealth }>();

const { t } = useI18n();

const isBroken = (topic: AdminEventSubTopicHealth): boolean =>
  !topic.enabled || Boolean(topic.lastError);

const topics = computed<AdminEventSubTopicHealth[]>(() =>
  [...props.tenant.topics].sort((a, b) =>
    Number(isBroken(b)) - Number(isBroken(a))));
const broken = computed(() => topics.value.filter(isBroken));
const firstBroken = computed(() => broken.value[0] ?? null);

// A ban and a disconnect need different steps, so each gets its own line. Both can be true.
const lockouts = computed<Lockout[]>(() => {
  const { bannedBotUsername, isDisconnected } = props.tenant;
  const found: Lockout[] = [];

  if (bannedBotUsername) {
    found.push({
      key: 'banned',
      label: t('dashboard.admin.eventsubHealth.banned'),
      step: t('dashboard.admin.eventsubHealth.bannedStep', { botName: bannedBotUsername }),
    });
  }

  if (isDisconnected) {
    found.push({
      key: 'disconnected',
      label: t('dashboard.admin.eventsubHealth.disconnected'),
      step: t('dashboard.admin.eventsubHealth.disconnectedStep'),
    });
  }

  return found;
});
</script>

<template>
  <Collapsible data-channel-row class="border-b border-border py-3 last:border-b-0">
    <div class="flex flex-wrap items-center gap-x-4 gap-y-1">
      <span class="w-36 shrink-0 truncate text-sm font-medium md:w-48">{{ tenant.channelDisplayName }}</span>
      <ul
        v-if="lockouts.length > 0"
        class="order-last min-w-0 basis-full space-y-2 md:order-0 md:flex-1 md:basis-0"
      >
        <li
          v-for="lockout in lockouts"
          :key="lockout.key"
          :data-lockout="lockout.key"
          class="flex flex-col gap-x-4 gap-y-0.5 md:flex-row"
        >
          <StatusBadge tone="bad" class="shrink-0 md:w-56" :label="lockout.label" />
          <span class="min-w-0 text-sm text-muted-foreground">{{ lockout.step }}</span>
        </li>
      </ul>
      <span v-if="lockouts.length === 0" class="shrink-0 md:w-56">
        <span v-if="topics.length === 0" class="text-sm text-muted-foreground">
          {{ $t('dashboard.admin.eventsubHealth.noSubscriptions') }}
        </span>
        <StatusBadge
          v-else-if="broken.length === 0"
          tone="ok"
          :label="$t('dashboard.admin.eventsubHealth.working')"
        />
        <StatusBadge
          v-else
          tone="bad"
          :label="$t('dashboard.admin.eventsubHealth.needAttention', { broken: broken.length, total: topics.length })"
        />
      </span>
      <span
        v-if="lockouts.length === 0"
        class="order-last min-w-0 basis-full text-sm text-muted-foreground truncate empty:hidden md:order-0 md:flex-1 md:basis-0"
      >
        <template v-if="firstBroken">
          {{ humanize(firstBroken.status) }}
        </template>
        <template v-else-if="topics.length > 0">
          {{ $t('dashboard.admin.eventsubHealth.subscriptions', { count: topics.length }) }}
        </template>
      </span>
      <CollapsibleTrigger
        v-if="topics.length > 0"
        data-details-toggle
        class="group ml-auto flex min-h-9 min-w-9 shrink-0 items-center justify-center gap-1 rounded-md px-2 py-1 text-sm text-muted-foreground outline-none hover:text-foreground focus-visible:ring-3 focus-visible:ring-ring/50"
      >
        {{ $t('dashboard.admin.eventsubHealth.details') }}
        <ChevronDown
          class="size-4 transition-transform group-data-[state=open]:rotate-180 motion-reduce:transition-none"
          aria-hidden="true"
        />
      </CollapsibleTrigger>
    </div>
    <CollapsibleContent>
      <RowGroup class="mt-3">
        <SummaryRow
          v-for="topic in topics"
          :key="topic.subscriptionId"
          data-topic-row
          :title="humanize(topic.eventType)"
        >
          <template #meta>
            <span class="flex flex-wrap gap-x-1">
              <span>{{ $t('dashboard.admin.eventsubHealth.columns.confirmed') }}</span>
              <DateTime :value="topic.lastConfirmedAt" variant="date" />
            </span>
            <span v-if="topic.lastError" data-topic-error class="block">{{ topic.lastError }}</span>
          </template>
          <template #end>
            <StatusBadge :tone="isBroken(topic) ? 'bad' : 'ok'" :label="humanize(topic.status)" />
          </template>
        </SummaryRow>
      </RowGroup>
    </CollapsibleContent>
  </Collapsible>
</template>
