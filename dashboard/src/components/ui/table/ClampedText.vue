<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Free text in a table: it wraps within a width limit and stops after two lines. A cut text shows
// all of it on hover, on keyboard focus and on click or tap (touch has no hover).
import { useResizeObserver } from '@vueuse/core';
import type { HTMLAttributes } from 'vue';
import { onMounted, onUpdated, ref, useTemplateRef } from 'vue';

import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from '@/components/ui/tooltip';
import { cn } from '@/lib/utils';

const props = defineProps<{ class?: HTMLAttributes['class'] }>();

const text = useTemplateRef<HTMLElement>('text');
const cut = ref(false);
const open = ref(false);

function measure(): void {
  const element = text.value;
  cut.value = !!element && element.scrollHeight > element.clientHeight;
}

// A cut text is its own control: the row around it must not act on the same click or key.
function toggle(event: Event): void {
  if (!cut.value)
    return;

  event.preventDefault();
  event.stopPropagation();
  open.value = !open.value;
}

useResizeObserver(text, measure);
onMounted(measure);
onUpdated(measure);
</script>

<template>
  <TooltipProvider :delay-duration="150">
    <Tooltip :open="open && cut" @update:open="open = $event">
      <TooltipTrigger as-child>
        <span
          data-slot="clamped-text"
          :tabindex="cut ? 0 : undefined"
          :role="cut ? 'button' : undefined"
          :class="cn(
            'block max-w-xs min-w-32 rounded-sm max-md:min-w-0',
            cut && 'cursor-pointer',
            props.class,
          )"
          @click="toggle"
          @keydown.enter="toggle"
          @keydown.space="toggle"
        >
          <span ref="text" data-clamp class="line-clamp-2 wrap-anywhere">
            <slot />
          </span>
        </span>
      </TooltipTrigger>
      <TooltipContent class="max-w-sm text-pretty" :collision-padding="8">
        <div class="max-h-60 overflow-y-auto whitespace-normal wrap-anywhere">
          <slot />
        </div>
      </TooltipContent>
    </Tooltip>
  </TooltipProvider>
</template>
