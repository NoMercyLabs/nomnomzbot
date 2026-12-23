<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A linked page as one small row under the message. A click opens the whole preview with the ways to open it.
// The thumbnail has a fixed size, so the feed does not jump when the picture loads.
import { computed, ref } from 'vue';

import {
  ResponsivePopover,
  ResponsivePopoverContent,
  ResponsivePopoverTrigger,
} from '@/components/ui/responsive-popover';

import { isWebAddress, type ShownPreview } from '../chatLinks';
import LinkPreviewDetails from './LinkPreviewDetails.vue';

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
  <ResponsivePopover>
    <ResponsivePopoverTrigger>
      <button
        data-link-preview
        type="button"
        class="flex max-w-full items-center gap-2 rounded-md border border-border bg-card p-1 pr-3 text-left text-card-foreground hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none sm:max-w-sm"
        :class="!imageUrl && 'pl-3'"
      >
        <img
          v-if="imageUrl"
          data-link-preview-image
          :src="imageUrl"
          alt=""
          loading="lazy"
          referrerpolicy="no-referrer"
          class="size-9 flex-none rounded-[calc(var(--radius-md)-4px)] bg-muted object-cover"
          @error="broken = true"
        />
        <span class="grid min-w-0">
          <span
            v-if="shown.preview.title"
            data-link-preview-title
            class="truncate text-sm font-medium"
          >{{ shown.preview.title }}</span>
          <span class="flex min-w-0 text-xs text-muted-foreground">
            <slot name="note"><span class="truncate">{{ shown.preview.host }}</span></slot>
          </span>
        </span>
      </button>
    </ResponsivePopoverTrigger>
    <ResponsivePopoverContent
      :title="$t('dashboard.chat.link.details')"
      align="start"
      class="w-96 max-w-[calc(100vw-2rem)] p-0"
    >
      <LinkPreviewDetails :shown="shown" :image-url="imageUrl" />
    </ResponsivePopoverContent>
  </ResponsivePopover>
</template>
