<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the server read from a linked page, as one link: site, title, description and picture.
// The picture box keeps its shape before the picture loads, so the feed does not jump.
import { computed, ref } from 'vue';

import { isWebAddress, type ShownPreview } from '../chatLinks';

const props = defineProps<{
  shown: ShownPreview;
  images: boolean;
}>();

const broken = ref(false);

const imageUrl = computed(() => {
  const url = props.shown.preview.imageUrl;

  return props.images && !broken.value && url && isWebAddress(url)
    ? url
    : null;
});
</script>

<template>
  <a
    data-link-preview
    :href="shown.href"
    target="_blank"
    rel="noopener noreferrer nofollow"
    :title="$t('dashboard.chat.link.opens', { host: shown.preview.host })"
    class="flex w-full max-w-sm flex-col overflow-hidden rounded-md border border-border bg-card text-card-foreground hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
  >
    <span v-if="imageUrl" class="block aspect-video bg-muted">
      <img
        data-link-preview-image
        :src="imageUrl"
        alt=""
        loading="lazy"
        referrerpolicy="no-referrer"
        class="size-full object-cover"
        @error="broken = true"
      />
    </span>
    <span class="grid gap-0.5 px-3 py-2 text-xs/5">
      <span class="truncate text-muted-foreground">{{ shown.preview.host }}</span>
      <span
        v-if="shown.preview.title"
        data-link-preview-title
        class="line-clamp-2 text-sm font-medium"
      >{{ shown.preview.title }}</span>
      <span
        v-if="shown.preview.description"
        data-link-preview-description
        class="line-clamp-2 text-muted-foreground"
      >{{ shown.preview.description }}</span>
    </span>
  </a>
</template>
