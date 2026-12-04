<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The code editor workspace: files on the left, tabs over the code, problems under it. The window around it
// (CodeEditorWindow) owns Save & Compile; Ctrl+S here asks it to save.
// The layout is the server editor's (approved 2026-10-17); the look is the dashboard's.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { inject, nextTick, onScopeDispose, ref, useTemplateRef, watch } from 'vue';
import AlertIcon from '~icons/nnz/alert-triangle';
import type { BuildError, EditorFiles } from '@/composables/useEditorBridge';
import EditorFileList from './EditorFileList.vue';
import EditorProblems from './EditorProblems.vue';
import EditorTabs from './EditorTabs.vue';
import { contextOf } from './editor-languages';
import { TEST_RUN_MARKER_OWNER, useCompileMarkers } from './useCompileMarkers';
import { useMonacoEditor } from './useMonacoEditor';
import { useMonacoTheme } from './useMonacoTheme';
import { useWorkspaceModels } from './useWorkspaceModels';
import { useWorkspaceProblems, type Problem } from './useWorkspaceProblems';
import { defaultLanguageSetup, languageSetupKey, sdkDeclarations } from './workspace-language';

const props = defineProps<{
  files: EditorFiles;
  entry: string;
  language: string;
  sdkTypes: string;
  sdkTypesUnavailable: boolean;
  // The errors of the last compile result; a new result replaces them.
  buildErrors?: readonly BuildError[];
  // The line the last test run threw on; a clean run clears it, a build result never does.
  runErrors?: readonly BuildError[];
}>();

const emit = defineEmits<{
  save: [];
  edit: [];
}>();

const setupLanguage = inject(languageSetupKey, defaultLanguageSetup);
// The setup registers the languages before its first await, so the models made next get them.
const languageServices = setupLanguage(sdkDeclarations(props.sdkTypes), contextOf(props.language));

onScopeDispose(() => {
  void languageServices.then((services) => services.dispose());
});

useMonacoTheme();

const models = useWorkspaceModels(monaco, props.files);
const problems = useWorkspaceProblems(models);
const showBuildErrors = useCompileMarkers(models, props.entry);

const showRunErrors = useCompileMarkers(models, props.entry, TEST_RUN_MARKER_OWNER);

watch(() => props.buildErrors, (errors) =>
  showBuildErrors(errors));

watch(() => props.runErrors, (errors) =>
  showRunErrors(errors));

const active = ref<string>(models.modelOf(props.entry)
  ? props.entry
  : models.paths[0] ?? '');
const host = useTemplateRef<HTMLElement>('host');
const editor = useMonacoEditor(host, () => models.modelOf(active.value), () =>
  emit('save'));

async function revealAt(path: string, line: number, column = 1): Promise<void> {
  active.value = path;
  // The editor switches its model on the next tick; the position must follow that switch.
  await nextTick();
  const position = { lineNumber: line, column };

  editor.value?.setPosition(position);
  editor.value?.revealPositionInCenter(position);
  editor.value?.focus();
}

function reveal(problem: Problem): Promise<void> {
  return revealAt(problem.path, problem.line, problem.column);
}

// Every keystroke in any file: the widget preview rebuilds from the files as edited.
const edits = models.paths.map((path) => models.modelOf(path)?.onDidChangeContent(() => emit('edit')));

onScopeDispose(() => edits.forEach((subscription) => subscription?.dispose()));

defineExpose({ snapshot: models.snapshot, reveal: revealAt });
</script>

<template>
  <div class="flex h-full min-h-0 flex-col gap-2 bg-background p-2 text-foreground" data-code-editor-workspace>
    <div class="flex min-h-0 flex-1 gap-2">
      <EditorFileList
        class="w-56 shrink-0 rounded-xl border bg-card p-2"
        :paths="models.paths"
        :active="active"
        @select="active = $event"
      />
      <main class="flex min-w-0 flex-1 flex-col gap-2">
        <p
          v-if="sdkTypesUnavailable"
          role="status"
          data-sdk-types-notice
          class="flex items-center gap-2 rounded-xl border bg-card px-3 py-2 text-sm"
        >
          <AlertIcon class="size-4 shrink-0 text-warning" aria-hidden="true" />
          {{ $t('codeEditor.labels.sdkTypesNotice') }}
        </p>
        <div class="flex min-h-0 flex-1 flex-col gap-2 rounded-xl border bg-card p-2">
          <EditorTabs v-model="active" :paths="models.paths" />
          <div ref="host" class="min-h-0 flex-1 overflow-hidden rounded-md" data-editor-host />
        </div>
        <div class="flex max-h-48 shrink-0 gap-2">
          <EditorProblems
            class="min-w-0 flex-1 rounded-xl border bg-card p-2"
            :problems="problems"
            @reveal="reveal"
          />
          <!-- Beside the problems: the run output the window adds (the console). -->
          <slot name="output" />
        </div>
      </main>
      <!-- The right column the window fills (the test run). -->
      <slot name="aside" />
    </div>
  </div>
</template>
