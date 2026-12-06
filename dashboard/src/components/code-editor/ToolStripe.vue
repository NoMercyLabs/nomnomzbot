<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The icon stripe on an edge of the editor, like the tool window bars of WebStorm and Rider: one square tile per tool
// window, its name and shortcut in a tooltip, the open one a soft accent tile (the dashboard NavRail's look). The
// lower group sits at the bottom of the stripe, as the bottom tool windows do in Rider.
import { Button } from '@/components/ui/button';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';

import type { ToolEntry, ToolWindows } from './useToolWindows';

defineProps<{
  windows: ToolWindows;
  top: readonly ToolEntry[];
  bottom?: readonly ToolEntry[];
  side: 'left' | 'right';
}>();
</script>

<template>
  <nav
    class="flex w-12 shrink-0 flex-col items-center gap-1 rounded-full border bg-card py-1.5"
    :aria-label="$t('codeEditor.labels.toolWindows')"
    :data-tool-stripe="side"
  >
    <template v-for="(group, index) in [top, bottom ?? []]" :key="index">
      <span v-if="index === 1" class="flex-1" />
      <Tooltip v-for="tool in group" :key="tool.id">
        <TooltipTrigger as-child>
          <Button
            variant="ghost"
            size="icon"
            class="relative"
            :class="windows.isOpen(tool.id) && 'bg-primary/15 text-primary hover:bg-primary/20 hover:text-primary'"
            :aria-label="tool.label"
            :aria-pressed="windows.isOpen(tool.id)"
            :data-tool="tool.id"
            @click="windows.toggle(tool.id)"
          >
            <component :is="tool.icon" class="size-5" aria-hidden="true" />
            <span
              v-if="tool.badge"
              class="absolute top-0.5 right-0.5 min-w-4 rounded-full bg-destructive px-1 text-[10px]/4 font-medium text-destructive-foreground"
              data-tool-badge
            >{{ tool.badge }}</span>
          </Button>
        </TooltipTrigger>
        <TooltipContent :side="side === 'left' ? 'right' : 'left'">
          {{ tool.tooltip }}
        </TooltipContent>
      </Tooltip>
    </template>
  </nav>
</template>
