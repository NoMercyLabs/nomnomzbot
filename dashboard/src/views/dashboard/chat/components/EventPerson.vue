<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who did it, at the start of an event line. An anonymous or erased person has no profile to open.
import { computed } from 'vue';

import type { ChatLine } from '@/api/chat';
import UserName from '@/components/layout/UserName.vue';
import { isAnonymous } from '@/realtime/eventTwins';

import { shownNameColor, type ChatDisplay } from '../chatDisplay';

const props = defineProps<{ line: ChatLine; display: ChatDisplay }>();

const nameColor = computed<string | undefined>(() =>
  shownNameColor(props.line.color, props.display.nameColors));
</script>

<template>
  <UserName v-if="isAnonymous(line)" :name="$t('dashboard.chat.event.anonymous')" />
  <UserName
    v-else
    :user-id="line.userId"
    :platform="line.provider"
    :name="line.displayName"
    :style="{ color: nameColor }"
  />
</template>
