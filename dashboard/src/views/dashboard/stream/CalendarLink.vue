<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The schedule as a calendar feed. People share calendar links, so this is the public Twitch feed: it needs
// no sign-in and carries no key. The bot's {schedule.ical} variable gives the same address.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useMyChannels } from '@/api/channels';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const channels = useMyChannels();

const url = computed<string | null>(() => {
  const channel = channels.data.value?.find((row) => row.id === channelId.value);

  if (channel?.provider !== 'twitch' || !channel.twitchChannelId) {
    return null;
  }

  const id = encodeURIComponent(channel.twitchChannelId);

  return `https://api.twitch.tv/helix/schedule/icalendar?broadcaster_id=${id}`;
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
