<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Search tool window: every match of the term in every file, grouped by file; a click opens the file at the
// match. It searches the live models, so it follows each keystroke in the editor too.
import type * as monaco from 'monaco-editor/editor/editor.api.js';
import { computed, ref } from 'vue';
import SearchIcon from '@/components/layout/SearchIcon.vue';
import { InputGroup, InputGroupAddon, InputGroupInput } from '@/components/ui/input-group';
import { Toggle } from '@/components/ui/toggle';
import { searchWorkspace, type FileHits } from './workspace-search';

const props = defineProps<{
  paths: readonly string[];
  modelOf: (path: string) => monaco.editor.ITextModel | undefined;
  // Grows with every edit in any file, so the results follow the text.
  revision: number;
}>();

const emit = defineEmits<{
  reveal: [path: string, line: number, column: number];
}>();

const term = ref<string>('');
const matchCase = ref<boolean>(false);

const results = computed<FileHits[]>(() => {
  void props.revision;

  return searchWorkspace(props.paths, props.modelOf, term.value, matchCase.value);
});
</script>

<template>
  <div class="flex min-h-0 flex-col gap-2" data-editor-search>
    <InputGroup>
      <InputGroupAddon>
        <SearchIcon />
      </InputGroupAddon>
      <InputGroupInput
        v-model="term"
        type="search"
        :placeholder="$t('codeEditor.labels.searchInFiles')"
        :aria-label="$t('codeEditor.labels.searchInFiles')"
        data-search-term
      />
      <InputGroupAddon align="inline-end">
        <Toggle
          v-model="matchCase"
          size="sm"
          class="h-6 min-w-6 px-1 font-mono text-xs"
          :aria-label="$t('codeEditor.labels.matchCase')"
          data-search-case
        >{{ $t('codeEditor.labels.matchCaseShort') }}</Toggle>
      </InputGroupAddon>
    </InputGroup>
    <p v-if="term !== '' && results.length === 0" class="px-1 text-sm text-muted-foreground">
      {{ $t('codeEditor.labels.noMatchesFor', { term }) }}
    </p>
    <ul class="flex min-h-0 flex-col gap-2 overflow-y-auto">
      <li v-for="file in results" :key="file.path" data-search-file>
        <p class="flex items-baseline gap-2 px-1 text-sm font-medium">
          <span class="min-w-0 flex-1 truncate">{{ file.path }}</span>
          <span class="shrink-0 text-xs text-muted-foreground">{{ file.hits.length }}</span>
        </p>
        <button
          v-for="hit in file.hits"
          :key="`${hit.line}:${hit.column}`"
          type="button"
          class="flex w-full items-baseline gap-2 rounded-md p-1 text-left text-sm outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
          data-search-hit
          @click="emit('reveal', file.path, hit.line, hit.column)"
        >
          <span class="w-8 shrink-0 text-right font-mono text-xs text-muted-foreground">{{ hit.line }}</span>
          <span class="min-w-0 flex-1 truncate font-mono text-xs">{{ hit.text }}</span>
        </button>
      </li>
    </ul>
  </div>
</template>
