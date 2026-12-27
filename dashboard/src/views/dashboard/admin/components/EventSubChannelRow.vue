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

// The words the bot stores for a topic whose permission the streamer never gave.
const MISSING_SCOPE = /^Missing required scope (\S+)$/;
// A short code from Twitch, like authorization_revoked. Anything else is a full message.
const REASON_CODE = /^[a-z_]+$/;

const { t, te } = useI18n();

const topics = computed<AdminEventSubTopicHealth[]>(() =>
  [...props.tenant.topics].sort((left, right) =>
    Number(right.isBroken) - Number(left.isBroken)));
const brokenTopics = computed(() => Number(props.tenant.brokenTopicCount));

// Why most of the broken topics are broken, in words where the bot knows them and else as Twitch said it.
const reason = computed<string>(() => {
  const given = props.tenant.reason ?? '';
  const scope = MISSING_SCOPE.exec(given)?.[1];

  if (scope !== undefined)
    return t('dashboard.admin.eventsubHealth.missingScope', { scope });

  if (!REASON_CODE.test(given))
    return given;

  const key = `dashboard.admin.eventsubHealth.reasons.${given}`;

  return te(key)
    ? t(key)
    : humanize(given);
});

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
      label: t('common.connection.disconnected'),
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
          v-else-if="!tenant.isBroken"
          tone="ok"
          :label="$t('dashboard.admin.eventsubHealth.working')"
        />
        <StatusBadge
          v-else
          tone="bad"
          :label="$t('dashboard.admin.eventsubHealth.needAttention', { broken: brokenTopics, total: topics.length })"
        />
      </span>
      <span
        v-if="lockouts.length === 0"
        class="order-last min-w-0 basis-full text-sm text-muted-foreground wrap-anywhere empty:hidden md:order-0 md:flex-1 md:basis-0"
      >
        <span v-if="reason" data-channel-reason>{{ reason }}</span>
        <template v-else-if="topics.length > 0">
          {{ $t('dashboard.admin.eventsubHealth.subscriptions', { count: topics.length }) }}
        </template>
      </span>
      <CollapsibleTrigger
        v-if="topics.length > 0"
        data-details-toggle
        class="group ml-auto flex min-h-9 min-w-9 shrink-0 items-center justify-center gap-1 rounded-md px-2 py-1 text-sm text-muted-foreground hover:text-foreground"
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
            <StatusBadge :tone="topic.isBroken ? 'bad' : 'ok'" :label="humanize(topic.status)" />
          </template>
        </SummaryRow>
      </RowGroup>
    </CollapsibleContent>
  </Collapsible>
</template>
