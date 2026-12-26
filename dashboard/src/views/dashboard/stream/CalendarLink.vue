<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The schedule as a calendar feed. A calendar app cannot sign in, so the address carries the channel's
// overlay key.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useOverlayKey } from '@/api/widgets';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { servedOrigin } from '@/lib/botAddress';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const query = useOverlayKey(channelId);

const url = computed<string | null>(() => {
  const key = query.data.value;

  if (!key)
    return null;

  const origin = servedOrigin.replace(/^https?:/, 'webcal:');
  const feed = `${origin}/api/v1/channels/${channelId.value}/live-ops/schedule/icalendar/subscribe`;

  return `${feed}?token=${encodeURIComponent(key)}`;
});
</script>

<template>
  <div v-if="url" data-calendar-link class="flex flex-col items-start gap-2">
    <CopyLinkButton :url="url" :label="t('dashboard.stream.schedule.calendarCopy')" />
    <p class="text-sm text-muted-foreground">
      {{ t('dashboard.stream.schedule.calendarHint') }}
    </p>
  </div>
</template>
