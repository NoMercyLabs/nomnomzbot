<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The follow bots the spam defense blocked, one row for each follow spike, newest first.
// list-order: newest first, as the server sends and pages them.
import { computed } from 'vue';

import { useFollowBotBlocks } from '@/api/spamCatches';
import ListPanel from '@/components/layout/ListPanel.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePagedRows } from '@/composables/usePagedRows';

import { groupBySpike } from '../followBotGroup';
import FollowBotGroupRow from './FollowBotGroupRow.vue';

const { channelId } = useCurrentChannel();
const blocks = useFollowBotBlocks(channelId);
const { rows, state, total } = usePagedRows(blocks);
const groups = computed(() => groupBySpike(rows.value, blocks.hasNextPage.value));
</script>

<template>
  <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.spamCatches.followBots.explain") }}</p>
  <ListPanel
    tier="lead"
    :title="$t('dashboard.settings.spamCatches.followBots.title')"
    :count="$t('dashboard.settings.spamCatches.followBots.count', { count: total })"
    :state="state"
    :empty-title="$t('dashboard.settings.spamCatches.followBots.emptyTitle')"
    :empty-text="$t('dashboard.settings.spamCatches.followBots.empty')"
    :error-text="$t('dashboard.settings.spamCatches.followBots.loadError')"
    :error="blocks.error.value"
    @retry="blocks.refetch()"
  >
    <FollowBotGroupRow v-for="group in groups" :key="group.batchId" :group="group" />
    <template v-if="blocks.hasNextPage.value" #footer>
      <ShowMoreFooter @more="blocks.fetchNextPage()" />
    </template>
  </ListPanel>
</template>
