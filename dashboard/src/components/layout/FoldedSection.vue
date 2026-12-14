<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A group of fields folded in one bordered section. Shut, its head still says what is set in it.
import ChevronDown from '~icons/nnz/chevron-down';

import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';

defineProps<{
  // Names the section's parts in the page: data-<name>-trigger and data-<name>-chevron.
  name: string;
  title: string;
  summary: string;
}>();

const open = defineModel<boolean>('open', { required: true });
</script>

<template>
  <Collapsible v-model:open="open" class="rounded-lg border border-border">
    <CollapsibleTrigger
      v-bind="{ [`data-${name}-trigger`]: '' }"
      type="button"
      class="group flex w-full items-center justify-between gap-3 rounded-lg px-3 py-2 text-left text-sm"
    >
      <span class="font-medium">{{ title }}</span>
      <span class="ml-auto truncate text-muted-foreground">{{ summary }}</span>
      <ChevronDown
        v-bind="{ [`data-${name}-chevron`]: '' }"
        class="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
      />
    </CollapsibleTrigger>
    <CollapsibleContent>
      <div class="border-t border-border p-3">
        <slot />
      </div>
    </CollapsibleContent>
  </Collapsible>
</template>
