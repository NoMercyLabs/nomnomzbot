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
import { computed, inject, nextTick, onScopeDispose, ref, useTemplateRef, watch } from 'vue';
import AlertIcon from '~icons/nnz/alert-triangle';
import type { BuildError, EditorFiles } from '@/composables/useEditorBridge';
import { Button } from '@/components/ui/button';
import { merge } from '@/lib/array';
import type { JsonValue } from '@/lib/json';
import EventTabBar from './fire/EventTabBar.vue';
import type { EventTabs } from './fire/useEventTabs';
import EditorFileList from './EditorFileList.vue';
import EditorProblems from './EditorProblems.vue';
import EditorSdkReference from './EditorSdkReference.vue';
import EditorTabs from './EditorTabs.vue';
import SplitHandle from './SplitHandle.vue';
import { contextOf } from './editor-languages';
import { TEST_RUN_MARKER_OWNER, useCompileMarkers } from './useCompileMarkers';
import { useEditorViewOptions } from './useEditorViewOptions';
import { useMonacoEditor } from './useMonacoEditor';
import { useMonacoTheme } from './useMonacoTheme';
import { useSplitter } from './useSplitter';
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
  // The JSON tabs of edited event samples (a widget only); they sit among the file tabs.
  eventTabs?: EventTabs;
}>();

const emit = defineEmits<{
  save: [];
  edit: [];
  fireEvent: [type: string, data: JsonValue];
  closeEvent: [];
}>();

const setupLanguage = inject(languageSetupKey, defaultLanguageSetup);
// The setup registers the languages before its first await, so the models made next get them.
const languageServices = setupLanguage(sdkDeclarations(props.sdkTypes), contextOf(props.language));

onScopeDispose(() => {
  void languageServices.then((services) => services.dispose());
});

useMonacoTheme();

// Every keystroke in any file, and every added, renamed or deleted file: the preview rebuilds from them.
const models = useWorkspaceModels(monaco, props.files, () =>
  emit('edit'));
const tabPaths = computed<readonly string[]>(() =>
  merge(models.paths.value, props.eventTabs?.paths.value ?? []));

function modelAt(path: string): monaco.editor.ITextModel | undefined {
  return models.modelOf(path) ?? props.eventTabs?.modelOf(path);
}

const problems = useWorkspaceProblems({ paths: () => tabPaths.value, modelOf: modelAt });
const showBuildErrors = useCompileMarkers(models, props.entry);

const showRunErrors = useCompileMarkers(models, props.entry, TEST_RUN_MARKER_OWNER);

watch(() => props.buildErrors, (errors) =>
  showBuildErrors(errors));

watch(() => props.runErrors, (errors) =>
  showRunErrors(errors));

const active = ref<string>(models.modelOf(props.entry)
  ? props.entry
  : models.paths.value[0] ?? '');
const host = useTemplateRef<HTMLElement>('host');
const editor = useMonacoEditor(host, () => modelAt(active.value), () =>
  emit('save'));
const viewOptions = useEditorViewOptions(editor);

// The widths the viewer drags the side panels to; the next open of the editor keeps them.
const sidebar = useSplitter({
  key: 'nnz.editor.sidebarWidth',
  initial: 224,
  min: 180,
  max: 480,
  side: 'left',
});
const asideSplit = useSplitter({
  key: 'nnz.editor.asideWidth',
  initial: 360,
  min: 260,
  max: 720,
  side: 'right',
});

// The event tab in view, null on a code file (server editor.js syncEventBar).
const eventType = computed<string | null>(() =>
  props.eventTabs?.paths.value.includes(active.value)
    ? props.eventTabs.typeOf(active.value)
    : null);

const canFire = computed<boolean>(() => {
  if (!props.eventTabs || eventType.value === null)
    return false;

  // Read so a keystroke in the tab re-checks the text.
  void props.eventTabs.revision.value;

  return props.eventTabs.parse(active.value).ok;
});

function fireEventTab(): void {
  const parsed = props.eventTabs?.parse(active.value);

  if (eventType.value === null || !parsed?.ok) return;

  emit('fireEvent', eventType.value, parsed.value);
}

function resetEventTab(): void {
  props.eventTabs?.reset(active.value);
}

function closeEventTab(): void {
  props.eventTabs?.close(active.value);
  active.value = props.entry;
  emit('closeEvent');
}

// Ctrl+Enter fires the event tab in view; on a code file the key does what the editor does with it.
let eventKey: monaco.editor.IContextKey<boolean> | undefined;

watch(editor, (instance) => {
  eventKey = instance?.createContextKey('nnzEventTab', eventType.value !== null);
  instance?.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Enter, fireEventTab, 'nnzEventTab');
});

watch(eventType, (type) =>
  eventKey?.set(type !== null));

async function revealAt(path: string, line: number, column = 1): Promise<void> {
  active.value = path;
  // The editor switches its model on the next tick; the position must follow that switch.
  await nextTick();
  const position = { lineNumber: line, column };

  editor.value?.setPosition(position);
  editor.value?.revealPositionInCenter(position);
  editor.value?.focus();
}

// Go to definition into another workspace file switches the tab; Monaco's standalone editor cannot open a model alone.
const openerSubscription = monaco.editor.registerEditorOpener({
  openCodeEditor: (source, resource, selectionOrPosition) => {
    const path = models.pathOf(resource);

    if (path === undefined || source !== editor.value)
      return false;

    const target = monaco.Range.isIRange(selectionOrPosition)
      ? { line: selectionOrPosition.startLineNumber, column: selectionOrPosition.startColumn }
      : { line: selectionOrPosition?.lineNumber ?? 1, column: selectionOrPosition?.column ?? 1 };

    void revealAt(path, target.line, target.column);

    return true;
  },
});

onScopeDispose(() => openerSubscription.dispose());

function reveal(problem: Problem): Promise<void> {
  return revealAt(problem.path, problem.line, problem.column);
}

// A click in the SDK reference puts the call at the cursor, in place of the selection.
function insertText(text: string): void {
  editor.value?.focus();
  editor.value?.trigger('sdk-reference', 'type', { text });
}

// A new or renamed file opens; a deleted one that was open gives way to the entry file.
function createFile(path: string): string | null {
  const created = models.create(path);

  if (created !== null) {
    active.value = created;
  }

  return created;
}

function renameFile(from: string, to: string): string | null {
  const renamed = models.rename(from, to);

  if (renamed !== null && active.value === from) {
    active.value = renamed;
  }

  return renamed;
}

function deleteFile(path: string): void {
  if (path === props.entry || !models.remove(path)) return;

  if (active.value === path) {
    active.value = props.entry;
  }
}

defineExpose({ snapshot: models.snapshot, reveal: revealAt });
</script>

<template>
  <div class="flex h-full min-h-0 flex-col gap-2 bg-background p-2 text-foreground" data-code-editor-workspace>
    <div class="flex min-h-0 flex-1 gap-2">
      <div
        class="flex shrink-0 flex-col gap-2 rounded-xl border bg-card p-2"
        :style="{ width: `${sidebar.width.value}px` }"
        data-editor-sidebar
      >
        <EditorFileList
          class="min-h-0 flex-1"
          :paths="models.paths.value"
          :active="active"
          :entry="props.entry"
          :create="createFile"
          :rename="renameFile"
          @select="active = $event"
          @delete="deleteFile"
        />
        <!-- Files, SDK reference and history share the height evenly and each scrolls on its own: a long
             history must never squeeze the file list to one row (seen live 2026-12-05). -->
        <EditorSdkReference
          v-if="!sdkTypesUnavailable"
          class="min-h-0 flex-1 border-t pt-2"
          :sdk-types="sdkTypes"
          @insert="insertText"
        />
        <div v-if="$slots.sidebar" class="min-h-0 flex-1 overflow-y-auto border-t pt-2" data-editor-sidebar-extra>
          <slot name="sidebar" />
        </div>
      </div>
      <SplitHandle :splitter="sidebar" :label="$t('codeEditor.labels.resizeSidebar')" />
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
          <EditorTabs v-model="active" :paths="tabPaths" />
          <EventTabBar
            v-if="eventType !== null"
            :type="eventType"
            :can-fire="canFire"
            @fire="fireEventTab"
            @reset="resetEventTab"
            @close="closeEventTab"
          />
          <div ref="host" class="min-h-0 flex-1 overflow-hidden rounded-md" data-editor-host />
          <div class="flex justify-end gap-1" data-editor-view-options>
            <Button
              variant="ghost"
              size="xs"
              data-view-wrap
              :aria-pressed="viewOptions.wrap.value"
              :title="$t('codeEditor.labels.toggleWordWrap')"
              @click="viewOptions.wrap.value = !viewOptions.wrap.value"
            >
              {{ viewOptions.wrap.value ? $t('codeEditor.labels.wrapOn') : $t('codeEditor.labels.wrapOff') }}
            </Button>
            <Button
              variant="ghost"
              size="xs"
              data-view-minimap
              :aria-pressed="viewOptions.minimap.value"
              :title="$t('codeEditor.labels.toggleMinimap')"
              @click="viewOptions.minimap.value = !viewOptions.minimap.value"
            >
              {{ viewOptions.minimap.value ? $t('codeEditor.labels.minimapOn') : $t('codeEditor.labels.minimapOff') }}
            </Button>
          </div>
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
      <template v-if="$slots.aside">
        <SplitHandle :splitter="asideSplit" :label="$t('codeEditor.labels.resizePanel')" />
        <div class="flex shrink-0 flex-col" :style="{ width: `${asideSplit.width.value}px` }" data-editor-aside>
          <slot name="aside" />
        </div>
      </template>
    </div>
  </div>
</template>
