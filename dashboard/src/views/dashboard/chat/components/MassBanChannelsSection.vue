<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Which channels a mass ban by this moderator reaches, one mark per channel. There is no switch here on purpose:
// a channel is switched on by its own streamer, on their Federation page (WP-MOD-50).
import { computed, ref } from 'vue';

import { useMassBanChannels, type MassBanChannel } from '@/api/massBanOptIn';
import FoldedSection from '@/components/layout/FoldedSection.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LoadingLine from '@/components/layout/LoadingLine.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { usePanelState } from '@/composables/usePanelState';
import { byText } from '@/lib/order';

const props = defineProps<{ channelId: string | null }>();

type Mark = 'own' | 'asksFirst' | 'waits' | 'onTheirWord' | 'on' | 'off' | 'notHere';

const open = ref(false);
const channels = useMassBanChannels(() => props.channelId);
const state = usePanelState(channels);

function markOf(channel: MassBanChannel): Mark {
  if (channel.isOwnChannel)
    return 'own';

  if (!channel.optIn)
    return channel.usesBot
      ? 'off'
      : 'notHere';

  if (channel.status === 'awaiting_approval')
    return 'asksFirst';

  if (channel.status === 'held_until_offline')
    return 'waits';

  return channel.optIn === 'moderator'
    ? 'onTheirWord'
    : 'on';
}

const byLogin = byText((channel: MassBanChannel) => channel.broadcasterLogin);

// The own channel first, then the channels that take part, then the rest; by name inside each group.
function groupOf(channel: MassBanChannel): number {
  if (channel.isOwnChannel)
    return 0;

  return channel.optIn
    ? 1
    : 2;
}

const rows = computed(() =>
  [...channels.data.value ?? []]
    .sort((left, right) => groupOf(left) - groupOf(right) || byLogin(left, right))
    .map((channel) => ({
      id: channel.broadcasterId,
      login: channel.broadcasterLogin,
      mark: markOf(channel),
      takesPart: groupOf(channel) < 2,
    })));

const takingPart = computed(() => rows.value.filter((row) => row.takesPart).length);
</script>

<template>
  <LoadingLine v-if="state === 'loading'">{{ $t('dashboard.chat.modTools.massBanChannels.loading') }}</LoadingLine>
  <InlineNotice v-else-if="state === 'error'" tone="error" compact @retry="channels.refetch()">
    {{ $t('dashboard.chat.modTools.massBanChannels.loadFailed') }}
  </InlineNotice>
  <FoldedSection
    v-else
    v-model:open="open"
    name="mass-ban-channels"
    :title="$t('dashboard.chat.modTools.massBanChannels.title')"
    :summary="$t('dashboard.chat.modTools.massBanChannels.summary', {
      on: takingPart,
      total: rows.length,
    })"
  >
    <p class="text-xs text-muted-foreground">
      {{ $t('dashboard.chat.modTools.massBanChannels.hint') }}
    </p>
    <ul class="mt-2 divide-y divide-border">
      <li
        v-for="row in rows"
        :key="row.id"
        :data-mass-ban-channel="row.login"
        :data-mark="row.mark"
        class="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 py-2"
      >
        <span class="min-w-0 text-sm font-medium wrap-break-word">{{ row.login }}</span>
        <StatusBadge
          :tone="row.takesPart
            ? 'ok'
            : 'off'"
          :label="$t(`dashboard.chat.modTools.massBanChannels.mark.${row.mark}`)"
        />
      </li>
    </ul>
  </FoldedSection>
</template>
