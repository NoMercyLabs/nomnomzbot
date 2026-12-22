<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The chat page header's More menu for a narrow pane: the least used tools, Copy dock link and Pop out, wait in
// it, so the search and the panel toggles keep one row.
import ArrowUpRight from '~icons/nnz/arrow-up-right';
import Link from '~icons/nnz/link';
import MenuDotsHorizontal from '~icons/nnz/menu-dots-horizontal';

import CopyStatus from '@/components/layout/CopyStatus.vue';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { useCopy } from '@/composables/useCopy';

defineProps<{ dockUrl: string }>();

defineEmits<{ popOut: [] }>();

const { copy, failed, message } = useCopy();
</script>

<template>
  <span class="inline-flex items-center gap-2">
    <DropdownMenu>
      <DropdownMenuTrigger as-child>
        <Button
          data-chat-more
          variant="ghost"
          size="icon"
          :aria-label="$t('dashboard.chat.dock.more')"
        >
          <MenuDotsHorizontal class="size-5" aria-hidden="true" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        <DropdownMenuItem data-more-dock-link @select="copy(dockUrl)">
          <Link aria-hidden="true" />
          {{ $t('dashboard.chat.copyDockLink') }}
        </DropdownMenuItem>
        <DropdownMenuItem data-more-popout @select="$emit('popOut')">
          <ArrowUpRight aria-hidden="true" />
          {{ $t('dashboard.chat.popout') }}
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
    <CopyStatus :message="message" :failed="failed" />
  </span>
</template>
