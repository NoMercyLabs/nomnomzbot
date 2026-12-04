<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The code editor workspace: files on the left, tabs over the code, problems under it, Save on top.
// The layout is the server editor's (approved 2026-10-17); the look is the dashboard's.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { inject, nextTick, onScopeDispose, ref, shallowRef, useTemplateRef } from 'vue';
import AlertIcon from '~icons/nnz/alert-triangle';
import { Button } from '@/components/ui/button';
import type { CompileFeedback, EditorFiles } from '@/composables/useEditorBridge';
import EditorFileList from './EditorFileList.vue';
import EditorProblems from './EditorProblems.vue';
import EditorTabs from './EditorTabs.vue';
import { contextOf } from './editor-languages';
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
  save: (files: EditorFiles) => Promise<CompileFeedback>;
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

const active = ref<string>(models.modelOf(props.entry)
  ? props.entry
  : models.paths[0] ?? '');
const saving = ref<boolean>(false);
const feedback = shallowRef<CompileFeedback>();

async function saveFiles(): Promise<void> {
  if (saving.value) return;

  saving.value = true;

  try {
    feedback.value = await props.save(models.snapshot());
  } finally {
    saving.value = false;
  }
}

const host = useTemplateRef<HTMLElement>('host');
const editor = useMonacoEditor(host, () => models.modelOf(active.value), () =>
  void saveFiles());

async function reveal(problem: Problem): Promise<void> {
  active.value = problem.path;
  // The editor switches its model on the next tick; the position must follow that switch.
  await nextTick();
  const position = { lineNumber: problem.line, column: problem.column };

  editor.value?.setPosition(position);
  editor.value?.revealPositionInCenter(position);
  editor.value?.focus();
}
</script>

<template>
  <div class="flex h-full min-h-0 flex-col gap-2 bg-background p-2 text-foreground" data-code-editor-workspace>
    <header class="flex items-center gap-3 px-2">
      <span class="truncate font-mono text-sm text-muted-foreground">{{ entry }}</span>
      <span class="flex-1" />
      <span
        v-if="feedback"
        role="status"
        class="truncate text-sm"
        :class="feedback.ok ? 'text-muted-foreground' : 'text-destructive'"
      >{{ feedback.message }}</span>
      <Button :disabled="saving" @click="saveFiles">
        {{ saving ? $t('codeEditor.labels.compiling') : $t('codeEditor.labels.saveAndCompile') }}
      </Button>
    </header>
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
        <EditorProblems
          class="max-h-48 shrink-0 rounded-xl border bg-card p-2"
          :problems="problems"
          @reveal="reveal"
        />
      </main>
    </div>
  </div>
</template>
