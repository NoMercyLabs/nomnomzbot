<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One tab per opened file over the code; the tab of the file in view is selected. A tab closes with its cross,
// a middle click, or Delete on the focused tab, as in WebStorm.
import { useTemplateRef } from 'vue';
import Cross from '~icons/nnz/cross';

import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useWheelSideways } from '@/composables/useWheelSideways';

const props = withDefaults(defineProps<{
  paths: readonly string[];
  closable: boolean;
  dirtyPaths?: readonly string[];
}>(), {
  dirtyPaths: () => [],
});

const emit = defineEmits<{ close: [path: string] }>();

const active = defineModel<string>({ required: true });
const strip = useTemplateRef('strip');

useWheelSideways(() => strip.value?.$el);

function fileName(path: string): string {
  return path.slice(path.lastIndexOf('/') + 1);
}
</script>

<template>
  <Tabs v-model="active" activation-mode="manual">
    <!-- Concentric: the card is radius-xl with p-2, so the list is radius-md, and a tab sits p-0.5 inside it. -->
    <!-- data-scroll-strip: the list shrinks to the panel and scrolls (styles/frame.css), never draws over the side panel. -->
    <TabsList ref="strip" class="max-w-full justify-start overflow-x-auto rounded-md p-0.5 scrollbar-none" data-scroll-strip>
      <div
        v-for="path in paths"
        :key="path"
        class="relative flex flex-none items-center"
        :data-editor-tab="path"
        @auxclick.middle.prevent="closable && emit('close', path)"
      >
        <!-- The browser hands every click inside a button to the button, so the cross lies over the tab's right
             padding as its sibling. The keyboard closes a focused tab with Delete. -->
        <TabsTrigger
          :value="path"
          :title="path"
          class="flex-none rounded-[calc(var(--radius-md)-var(--s0_5))]"
          :aria-keyshortcuts="closable ? 'Delete' : undefined"
          @keydown.delete.prevent="closable && emit('close', path)"
        >
          {{ fileName(path) }}
          <span
            v-if="props.dirtyPaths.includes(path)"
            class="size-1.5 flex-none rounded-full bg-foreground/60"
            role="img"
            :aria-label="$t('codeEditor.labels.unsavedTab')"
            data-editor-tab-dirty
          />
          <!-- The room the cross lies over. -->
          <span v-if="closable" class="w-5 flex-none" aria-hidden="true" />
        </TabsTrigger>
        <span
          v-if="closable"
          class="absolute right-1.5 grid size-5 cursor-pointer place-content-center rounded-sm text-muted-foreground hover:bg-muted hover:text-foreground"
          :title="$t('codeEditor.labels.closeTab', { name: fileName(path) })"
          aria-hidden="true"
          data-editor-tab-close
          @click="emit('close', path)"
        >
          <Cross class="size-4" />
        </span>
      </div>
    </TabsList>
  </Tabs>
</template>
