<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One tab per file over the code; the tab of the open file is selected.
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';

defineProps<{ paths: readonly string[] }>();

const active = defineModel<string>({ required: true });

function fileName(path: string): string {
  return path.slice(path.lastIndexOf('/') + 1);
}
</script>

<template>
  <Tabs v-model="active" activation-mode="manual">
    <!-- Concentric: the card is radius-xl with p-2, so the list is radius-md, and a tab sits p-0.5 inside it. -->
    <!-- data-scroll-strip: the list shrinks to the panel and scrolls (styles/frame.css), never draws over the side panel. -->
    <TabsList class="max-w-full justify-start overflow-x-auto rounded-md p-0.5 scrollbar-none" data-scroll-strip>
      <TabsTrigger
        v-for="path in paths"
        :key="path"
        :value="path"
        :title="path"
        class="flex-none rounded-[calc(var(--radius-md)-var(--s0_5))]"
      >
        {{ fileName(path) }}
      </TabsTrigger>
    </TabsList>
  </Tabs>
</template>
