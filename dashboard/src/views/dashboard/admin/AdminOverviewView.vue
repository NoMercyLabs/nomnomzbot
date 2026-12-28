<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The platform admin's first page: the numbers of the whole deployment, read from admin/stats and
// refreshed on its own. Only a system status other than healthy takes the warning color.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useAdminStats } from '@/api/adminOverview';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatStrip from '@/components/layout/StatStrip.vue';
import StatTile from '@/components/layout/StatTile.vue';
import { usePanelState } from '@/composables/usePanelState';
import { humanize } from '@/lib/text';

import BrokenChannelsNotice from './components/BrokenChannelsNotice.vue';

const SECONDS_PER_MINUTE: number = 60;
const SECONDS_PER_HOUR: number = 3600;
const SECONDS_PER_DAY: number = 86_400;

const { t } = useI18n();

const stats = useAdminStats();
const panelState = usePanelState(stats, (data) =>
  data === null);

const brokenChannels = computed(() => Number(stats.data.value?.brokenChannels ?? 0));
const healthy = computed<boolean>(() => stats.data.value?.systemStatus === 'healthy');

const statusLabel = computed<string>(() => {
  const status = stats.data.value?.systemStatus ?? '';

  return t(`dashboard.admin.overview.status.${status}`, humanize(status));
});

const uptime = computed<string>(() => {
  const seconds = Number(stats.data.value?.botUptimeSeconds ?? 0);

  return t('dashboard.admin.overview.uptimeValue', {
    days: Math.floor(seconds / SECONDS_PER_DAY),
    hours: Math.floor((seconds % SECONDS_PER_DAY) / SECONDS_PER_HOUR),
    minutes: Math.floor((seconds % SECONDS_PER_HOUR) / SECONDS_PER_MINUTE),
  });
});
</script>

<template>
  <PageHeader :title="$t('dashboard.admin.overview.title')" :crumb="$t('dashboard.admin.crumb')" />
  <PageBody data-page-body>
    <BrokenChannelsNotice v-if="brokenChannels > 0" :count="brokenChannels" />
    <PanelCard
      tier="lead"
      :title="$t('dashboard.admin.overview.panel')"
      :description="$t('dashboard.admin.overview.refresh')"
      :state="panelState"
      :error="stats.error.value"
      skeleton="tiles"
      :skeleton-count="6"
      :empty-text="$t('dashboard.admin.overview.empty')"
      :error-text="$t('dashboard.admin.overview.error')"
      @retry="stats.refetch()"
    >
      <StatStrip v-if="stats.data.value">
        <StatTile
          :label="$t('dashboard.admin.overview.channels')"
          :value="Number(stats.data.value.totalChannels)"
          :context="$t('dashboard.admin.overview.channelsContext', { active: Number(stats.data.value.activeChannels) })"
        />
        <StatTile
          :label="$t('dashboard.admin.overview.live')"
          :value="Number(stats.data.value.liveChannels)"
          :context="$t('dashboard.admin.overview.liveContext')"
        />
        <StatTile
          :label="$t('dashboard.admin.overview.users')"
          :value="Number(stats.data.value.totalUsers)"
          :context="$t('dashboard.admin.overview.usersContext')"
        />
        <StatTile
          :label="$t('dashboard.admin.overview.system')"
          :value="statusLabel"
          :warn="!healthy"
          :context="$t('dashboard.admin.overview.systemContext')"
        />
        <StatTile
          :label="$t('dashboard.admin.overview.uptime')"
          :value="uptime"
          :context="$t('dashboard.admin.overview.uptimeContext')"
        />
        <StatTile
          :label="$t('dashboard.admin.overview.events')"
          :value="Number(stats.data.value.eventsProcessedToday)"
          :context="$t('dashboard.admin.overview.eventsContext')"
        />
      </StatStrip>
    </PanelCard>
    <p class="text-sm text-muted-foreground">
      {{ $t('dashboard.admin.overview.restricted') }}
    </p>
  </PageBody>
</template>
