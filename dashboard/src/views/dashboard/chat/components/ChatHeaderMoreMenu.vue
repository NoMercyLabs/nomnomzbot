<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The chat toolbar's More menu: whatever the one-row bar has no room for waits in it.
import ArrowUpRight from '~icons/nnz/arrow-up-right';
import Link from '~icons/nnz/link';
import MenuDotsHorizontal from '~icons/nnz/menu-dots-horizontal';

import type { ChatTool, ToolbarTool } from './chatTools';
import CopyStatus from '@/components/layout/CopyStatus.vue';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { useCopy } from '@/composables/useCopy';

defineProps<{
  dockUrl: string;
  links: boolean;
  tools: readonly ToolbarTool[];
}>();

defineEmits<{
  popOut: [];
  toggle: [key: ChatTool];
}>();

const { copy, failed, message } = useCopy();
</script>

<template>
  <span class="inline-flex items-center gap-2">
    <DropdownMenu>
      <DropdownMenuTrigger as-child>
        <Button
          data-chat-more
          variant="outline"
          size="icon"
          class="button-icon-only border-input"
          :aria-label="$t('dashboard.chat.dock.more')"
        >
          <MenuDotsHorizontal class="size-5" aria-hidden="true" />
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        <DropdownMenuCheckboxItem
          v-for="tool in tools"
          :key="tool.key"
          v-bind="{ [tool.menuMarker]: '' }"
          :model-value="tool.open"
          opens-panel
          @update:model-value="$emit('toggle', tool.key)"
        >
          <component :is="tool.icon" aria-hidden="true" />
          {{ tool.label }}
          <span v-if="tool.count !== undefined" class="ml-auto pl-3 tabular-nums text-muted-foreground">
            {{ tool.count }}
          </span>
        </DropdownMenuCheckboxItem>
        <template v-if="links">
          <DropdownMenuItem data-more-dock-link @select="copy(dockUrl)">
            <Link aria-hidden="true" />
            {{ $t('dashboard.chat.copyDockLink') }}
          </DropdownMenuItem>
          <DropdownMenuItem data-more-popout @select="$emit('popOut')">
            <ArrowUpRight aria-hidden="true" />
            {{ $t('dashboard.chat.popout') }}
          </DropdownMenuItem>
        </template>
      </DropdownMenuContent>
    </DropdownMenu>
    <CopyStatus :message="message" :failed="failed" />
  </span>
</template>
