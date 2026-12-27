<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The way back to the guide after "Later". The page shows it only while nobody was picked to speak in that chat.
import { computed } from 'vue';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';

const props = defineProps<{ platform: 'twitch' | 'kick' }>();

const words = computed(() =>
  props.platform === 'kick'
    ? 'dashboard.home.botGuide.kick'
    : 'dashboard.home.botGuide');
const guide = computed(() => ({
  name: 'dashboard-bot-guide',
  query: props.platform === 'kick'
    ? { on: 'kick' }
    : {},
}));
</script>

<template>
  <!-- On a phone the button stands under the text instead of squeezing it. -->
  <InlineNotice
    tone="info"
    data-slot="bot-guide-card"
    class="max-sm:flex-col max-sm:items-start"
    :title="$t(`${words}.title`)"
  >
    {{ $t(`${words}.description`) }}
    <template #action>
      <Button as-child>
        <RouterLink :to="guide">
          {{ $t(`${words}.action`) }}
        </RouterLink>
      </Button>
    </template>
  </InlineNotice>
</template>
