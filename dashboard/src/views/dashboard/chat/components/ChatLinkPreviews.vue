<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The preview cards under a chat message, one per address the server previewed.
import { computed } from 'vue';

import type { ChatLine } from '@/api/chat';

import type { ChatDisplay } from '../chatDisplay';
import { linkPreviews } from '../chatLinks';
import LinkPreviewCard from './LinkPreviewCard.vue';

const props = defineProps<{
  fragments: ChatLine['fragments'];
  display: Pick<ChatDisplay, 'linkPreviews' | 'previewImages'>;
}>();

const cards = computed(() =>
  props.display.linkPreviews
    ? linkPreviews(props.fragments)
    : []);
</script>

<template>
  <div v-if="cards.length > 0" data-link-previews class="mt-1 grid gap-1">
    <LinkPreviewCard
      v-for="card in cards"
      :key="card.href"
      :shown="card"
      :images="display.previewImages"
    />
  </div>
</template>
