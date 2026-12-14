<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Code mode's left panel: the picked widget's files in the code editor's own tree, read only (Stoney 2026-12-14:
// "when going to code edit on a widget, it does not change the sidebar to be its viewer").
import type { Widget } from '@/api/widgets';
import EditorFileList from '@/components/code-editor/EditorFileList.vue';

defineProps<{
  widget: Widget | null;
  paths: readonly string[];
  active: string;
  entry: string;
}>();

const emit = defineEmits<{ select: [path: string] }>();

// The viewer never names a file.
function refuse(): null {
  return null;
}
</script>

<template>
  <section
    class="flex min-h-0 w-64 shrink-0 flex-col gap-1 overflow-hidden rounded-xl border bg-card p-2"
    :aria-label="$t('dashboard.visualEditor.code.files')"
    data-ve-files
  >
    <header class="flex h-9 shrink-0 items-center pl-2">
      <h2 class="truncate text-xs font-medium text-muted-foreground">
        {{ widget?.name ?? $t('dashboard.visualEditor.code.files') }}
      </h2>
    </header>
    <div class="flex min-h-0 flex-1 flex-col overflow-y-auto">
      <p v-if="!widget" class="px-2 text-sm text-muted-foreground">
        {{ $t('dashboard.visualEditor.code.pick') }}
      </p>
      <EditorFileList
        v-else
        readonly
        :paths="paths"
        :active="active"
        :entry="entry"
        :create="refuse"
        :rename="refuse"
        :adding="false"
        :problems="[]"
        @select="emit('select', $event)"
      />
    </div>
  </section>
</template>
