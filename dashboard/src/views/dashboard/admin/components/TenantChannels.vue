<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The channels of one streamer, one line per platform: which channel, its status, live or not, and its plan.
// On a wide screen the lines share their columns; on a phone the name stands above the rest.
import { useI18n } from 'vue-i18n';

import type { AdminTenant } from '@/api/admin';
import { tierNameOf, type BillingTier } from '@/api/billing';
import PlatformMark from '@/components/layout/PlatformMark.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { DASH } from '@/lib/text';

import { statusTone } from './channelDisplay';

defineProps<{
  channels: AdminTenant['channels'];
  tiers: readonly Pick<BillingTier, 'displayName' | 'key'>[] | undefined;
}>();

const { t } = useI18n();
</script>

<template>
  <ul class="flex flex-col gap-2 md:grid md:w-fit md:grid-cols-[repeat(4,auto)] md:gap-x-4 md:gap-y-1">
    <!-- list-order: the bot sends the main channel first -->
    <li
      v-for="channel in channels"
      :key="channel.broadcasterId"
      data-tenant-channel
      class="flex flex-wrap items-center gap-x-4 gap-y-1 md:col-span-full md:grid md:grid-cols-subgrid"
    >
      <span class="flex min-w-0 items-center gap-2 max-md:w-full">
        <PlatformMark :platform="channel.provider" />
        <span class="max-w-xs min-w-32 whitespace-normal wrap-anywhere">{{ channel.name }}</span>
      </span>
      <StatusBadge
        :tone="statusTone(channel.status)"
        :label="t(`dashboard.admin.status.${channel.status}`)"
      />
      <StatusBadge v-if="channel.isLive" tone="live" :label="t('dashboard.admin.live.live')" />
      <span v-else class="text-muted-foreground">{{ t('dashboard.admin.live.offline') }}</span>
      <!-- A plan shows by its name, never its key; a plan the list does not know shows a dash. -->
      <span>{{ tierNameOf(tiers, channel.billingTierKey) ?? DASH }}</span>
    </li>
  </ul>
</template>
