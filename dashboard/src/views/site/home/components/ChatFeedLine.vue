<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One line of a chat feed on the public pages, with the parts a real chat line has: the time, the profile picture,
// the role's badge and the name in the viewer's chat color (Stoney, 2026-12-22: "make sure it looks like a real
// chat feed with badges and an avatar and a timestamp"). The message is the slot, so a screen can mark parts of it.
// The dashboard's own chat line (views/dashboard/chat/components/ChatLine.vue) needs a signed-in channel, so the
// public pages draw this light one.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { sampleColor } from '../preview/sampleChannel';
import { avatarOf, badgeUrls, BOT, roleOf } from '../preview/sampleViewers';

const props = defineProps<{
  name: string;
  // When the line was posted.
  at: Date;
  // A removed message is struck through, as the dashboard shows it.
  removed?: boolean;
}>();

const { d } = useI18n();
const role = computed(() => roleOf(props.name));
const badge = computed(() =>
  role.value
    ? badgeUrls(role.value)[2]
    : undefined);
const color = computed(() =>
  props.name === BOT.name
    ? BOT.color
    : sampleColor(props.name) ?? undefined);
</script>

<template>
  <p class="flex items-start gap-2 text-sm/6" data-chat-line>
    <time class="flex-none tabular-nums opacity-60" :datetime="at.toISOString()">
      {{ d(at, { hour: '2-digit', minute: '2-digit' }) }}
    </time>
    <img :src="avatarOf(name)" alt="" class="mt-0.5 size-5 flex-none rounded-full">
    <span class="min-w-0" :class="{ 'line-through opacity-60': removed }">
      <img
        v-if="badge"
        :src="badge"
        alt=""
        class="mr-1 inline size-4 align-[-0.15em]"
        data-chat-badge
      >
      <b class="mr-1.5" :style="{ color }">{{ name }}</b>
      <slot />
    </span>
  </p>
</template>
