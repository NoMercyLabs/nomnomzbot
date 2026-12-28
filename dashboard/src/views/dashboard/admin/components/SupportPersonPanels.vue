<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One person's real state: who they are, and their standing in every channel, each row named for its channel.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSupportPerson } from '@/api/adminSupport';
import KeyValueList from '@/components/layout/KeyValueList.vue';
import type { KeyValueItem } from '@/components/layout/keyValueItem';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';
import { merge } from '@/lib/array';
import { compareText } from '@/lib/order';

const props = defineProps<{ personId: string; justification: string }>();

const { t } = useI18n();

const query = useSupportPerson(
  () => props.personId,
  () => props.justification,
);
const person = computed(() => query.data.value ?? null);
const state = usePanelState(query, (data) =>
  data === null);

const time = useTime();

const facts = computed<KeyValueItem[]>(() => [
  { label: t('dashboard.admin.support.facts.username'), value: person.value?.username },
  { label: t('dashboard.admin.support.facts.platform'), value: person.value?.platform },
  { label: t('dashboard.admin.support.facts.twitchId'), value: person.value?.twitchUserId },
  {
    label: t('dashboard.admin.support.facts.lastSeen'),
    value: person.value?.lastSeenAt
      ? time.date(person.value.lastSeenAt)
      : null,
  },
]);

type Standing = {
  key: string;
  channel: string;
  kind: string;
  value: string;
};

const standings = computed<Standing[]>(() => {
  const view = person.value;

  if (!view)
    return [];

  const community = view.communityStandings.map((row) => ({
    key: `c-${row.broadcasterId}`,
    channel: row.channelName,
    kind: t('dashboard.admin.support.standing.community'),
    value: row.standing,
  }) as const satisfies Standing);
  const moderation = view.moderationStandings.map((row) => ({
    key: `m-${row.broadcasterId}-${row.provider}`,
    channel: row.channelName,
    kind: t('dashboard.admin.support.standing.moderation'),
    value: row.reason
      ? `${row.standing}: ${row.reason}`
      : row.standing,
  }) as const satisfies Standing);
  const trust = view.trustScores.map((row) => ({
    key: `t-${row.broadcasterId}`,
    channel: row.channelName,
    kind: t('dashboard.admin.support.standing.trust'),
    value: String(row.trustScore),
  }) as const satisfies Standing);

  return Array.from(merge(community, moderation, trust))
    .sort((left, right) =>
      compareText(left.channel, right.channel) || compareText(left.kind, right.kind));
});
</script>

<template>
  <PanelCard
    :title="t('dashboard.admin.support.facts.title')"
    pad
    :state="state"
    :error="query.error.value"
    :error-text="t('dashboard.admin.support.error')"
    @retry="query.refetch()"
  >
    <div v-if="person" class="grid gap-4">
      <KeyValueList :items="facts" />
      <RowGroup>
        <SummaryRow
          v-for="row in standings"
          :key="row.key"
          data-standing-row
          :title="row.channel"
          :detail="`${row.kind} ${row.value}`"
        />
      </RowGroup>
    </div>
  </PanelCard>
</template>
