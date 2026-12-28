<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The messages the spam defense judged, newest first.
import { useSpamDetections } from '@/api/spamCatches';
import ListPanel from '@/components/layout/ListPanel.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePagedRows } from '@/composables/usePagedRows';

import MessageCatchRow from './MessageCatchRow.vue';

const { channelId } = useCurrentChannel();
const detections = useSpamDetections(channelId);
const { rows, state } = usePagedRows(detections);
</script>

<template>
  <p class="text-sm text-muted-foreground">{{ $t("dashboard.settings.spamCatches.messages.explain") }}</p>
  <ListPanel
    tier="lead"
    :title="$t('dashboard.settings.spamCatches.messages.title')"
    :state="state"
    :empty-title="$t('dashboard.settings.spamCatches.messages.emptyTitle')"
    :empty-text="$t('dashboard.settings.spamCatches.messages.empty')"
    :error-text="$t('dashboard.settings.spamCatches.messages.loadError')"
    @retry="detections.refetch()"
  >
    <MessageCatchRow v-for="detection in rows" :key="detection.id" :detection="detection" />
    <template v-if="detections.hasNextPage.value" #footer>
      <ShowMoreFooter @more="detections.fetchNextPage()" />
    </template>
  </ListPanel>
</template>
