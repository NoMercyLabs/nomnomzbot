<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The project's files, one row each; the open file is marked.
import FileIcon from '~icons/nnz/file-lines';

defineProps<{
  paths: readonly string[];
  active: string;
}>();

const emit = defineEmits<{ select: [path: string] }>();
</script>

<template>
  <nav class="flex min-h-0 flex-col gap-2 overflow-y-auto" :aria-label="$t('codeEditor.labels.explorer')">
    <h2 class="px-2 pt-1 text-xs font-medium text-muted-foreground">
      {{ $t('codeEditor.labels.explorer') }}
    </h2>
    <ul class="flex flex-col gap-0.5">
      <li v-for="path in paths" :key="path">
        <button
          type="button"
          data-editor-file
          :title="path"
          :aria-current="path === active ? 'page' : undefined"
          class="flex w-full items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm text-muted-foreground transition-colors outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring aria-[current=page]:bg-muted aria-[current=page]:text-foreground"
          @click="emit('select', path)"
        >
          <FileIcon class="size-4 shrink-0" aria-hidden="true" />
          <span class="truncate">{{ path }}</span>
        </button>
      </li>
    </ul>
  </nav>
</template>
