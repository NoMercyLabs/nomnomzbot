<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Wraps one control that is off and says why. A disabled control gets no pointer or focus, so this span takes
// both and opens the tooltip. A phone and a tablet have no hover: there the reason is text under the control.
// It brings its own TooltipProvider, so a control in a portal or outside the frame can use it too.
import { computed } from 'vue';

import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from '@/components/ui/tooltip';
import { useNarrowScreen, useTouchScreen } from '@/composables/useLayout';

defineProps<{ reason: string }>();

const narrow = useNarrowScreen();
const touch = useTouchScreen();
const inView = computed<boolean>(() => narrow.value || touch.value);
</script>

<template>
  <!-- The span takes over the place its control asked for in the row around it. -->
  <span
    v-if="inView"
    data-slot="off-reason"
    class="inline-flex max-w-full min-w-0 flex-col gap-1 has-[>.flex-1]:flex-1 has-[>.ml-auto]:ml-auto
      has-[>.w-full]:w-full"
  >
    <slot />
    <span data-slot="off-reason-text" class="text-xs text-pretty whitespace-normal text-muted-foreground">{{
      reason
    }}</span>
  </span>
  <TooltipProvider v-else>
    <Tooltip>
      <TooltipTrigger as-child>
        <span
          data-slot="off-reason"
          tabindex="0"
          class="inline-flex max-w-full cursor-not-allowed rounded-md has-[>.flex-1]:flex-1
            has-[>.ml-auto]:ml-auto has-[>.w-full]:w-full"
        >
          <slot />
        </span>
      </TooltipTrigger>
      <TooltipContent>{{ reason }}</TooltipContent>
    </Tooltip>
  </TooltipProvider>
</template>
