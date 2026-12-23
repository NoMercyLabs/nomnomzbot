<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Everything the server read from a linked page, with the ways to open it. The picture and the words scroll,
// so the buttons stay in view.
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import { Button } from '@/components/ui/button';
import { usePhone } from '@/composables/useLayout';

import { inObsBrowser, openLinkWindow, type ShownPreview } from '../chatLinks';

defineProps<{
  shown: ShownPreview;
  imageUrl: string | null;
}>();

const obs = inObsBrowser();
// A phone browser has no second window: it would open one more tab.
const phone = usePhone();
</script>

<template>
  <div
    data-link-details
    class="flex max-h-[calc(var(--reka-popover-content-available-height)-1rem)] min-h-0 flex-col"
  >
    <div class="flex min-h-0 flex-col gap-3 overflow-y-auto p-4">
      <img
        v-if="imageUrl"
        data-link-details-image
        :src="imageUrl"
        alt=""
        referrerpolicy="no-referrer"
        class="mx-auto max-h-48 max-w-full flex-none rounded-sm"
      />
      <div class="grid gap-1">
        <p class="text-xs text-muted-foreground wrap-anywhere">{{ shown.preview.host }}</p>
        <p
          v-if="shown.preview.title"
          class="text-base font-medium text-pretty wrap-anywhere"
        >{{ shown.preview.title }}</p>
        <p
          v-if="shown.preview.description"
          class="text-sm text-pretty text-muted-foreground wrap-anywhere"
        >{{ shown.preview.description }}</p>
      </div>
    </div>
    <div class="flex flex-none flex-wrap gap-2 border-t border-border p-4">
      <Button as-child class="phone:w-full">
        <a
          data-link-open-tab
          :href="shown.href"
          target="_blank"
          rel="noopener noreferrer nofollow"
        >{{ $t('dashboard.chat.link.openTab') }}</a>
      </Button>
      <Button
        v-if="!phone"
        data-link-open-window
        type="button"
        variant="outline"
        @click="openLinkWindow(shown.href)"
      >{{ $t('dashboard.chat.link.openWindow') }}</Button>
      <CopyLinkButton v-if="obs" :url="shown.href" :label="$t('dashboard.chat.link.copy')" />
    </div>
  </div>
</template>
