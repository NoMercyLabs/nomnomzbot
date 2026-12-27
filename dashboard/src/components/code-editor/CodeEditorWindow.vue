<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The code editor window: a top bar (title, Close, Save & Compile) over the workspace. It takes the props of
// CodeEditor.vue so it can replace the frame in one line; the props it does not use yet are later steps.
// Close, Esc and the back button ask first when edits are unsaved (server editor.js requestClose).
import { createReusableTemplate, useDebounceFn, useEventListener } from '@vueuse/core';
import { computed, inject, onBeforeUnmount, onMounted, ref, shallowRef, useTemplateRef, watch, type VNode } from 'vue';
import { useI18n } from 'vue-i18n';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DateTime from '@/components/layout/DateTime.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import RefreshIcon from '~icons/nnz/arrow-refresh-horizontal';
import ClearIcon from '~icons/nnz/eraser';
import { Button } from '@/components/ui/button';
import { useBackLayer } from '@/composables/useBackCloses';
import type {
  CompileFeedback,
  EditorFiles,
  EditorHistoryRunner,
  EditorWidget,
  EditorOutcome,
  PreviewActionRequest,
  PreviewActionResult,
  TestRunRequest,
  TestRunResult,
  TestTrigger,
  VersionsPage,
} from '@/composables/useEditorBridge';
import type { JsonObject, JsonValue } from '@/lib/json';
import CodeEditorWorkspace from './CodeEditorWorkspace.vue';
import { editorHostKey } from './editorHost';
import EditorConsole from './EditorConsole.vue';
import EditorHistory from './EditorHistory.vue';
import EditorTestRunForm from './EditorTestRunForm.vue';
import EditorTestRunResult from './EditorTestRunResult.vue';
import { contextOf } from './editor-languages';
import { joinSampleFiles, splitSampleFiles } from './fire/event-sample-files';
import { useEventTabs } from './fire/useEventTabs';
import type { EditorLibrary } from './library-files';
import { liveStockSamples, useLiveMusic } from './preview/live-music';
import type { FileLine } from './preview/stack-location';
import WidgetPreviewPane from './preview/WidgetPreviewPane.vue';
import { readInputs, type ScriptInputs } from './script-inputs';
import type { UploadMedia } from './useAddFiles';
import { useCodeDraft } from './useCodeDraft';
import { useEditorConsole } from './useEditorConsole';
import { useTestRun } from './useTestRun';
import { useUnsavedChanges } from './useUnsavedChanges';

const props = withDefaults(
  defineProps<{
    title: string;
    files: EditorFiles;
    // The saved copy, for an editor that opens with work not saved yet; without it `files` is the saved copy.
    savedFiles?: EditorFiles;
    entry: string;
    // Names the project in this browser, so its unsaved code is kept there.
    draftKey?: string;
    language?: string;
    sdkTypes?: string;
    sdkTypesUnavailable?: boolean;
    libraries?: readonly EditorLibrary[];
    testTriggers?: TestTrigger[];
    widget?: EditorWidget;
    fireSamples?: JsonObject;
    fireSamplesError?: string;
    eventSubscriptions?: string[];
    save: (files: EditorFiles) => Promise<CompileFeedback>;
    initialHistory?: VersionsPage;
    history?: EditorHistoryRunner;
    testRun?: (request: TestRunRequest) => Promise<EditorOutcome<TestRunResult>>;
    previewAction?: (request: PreviewActionRequest) => Promise<PreviewActionResult>;
    // The widget's saved build; the preview's first frame runs it instead of building the code here.
    prebuilt?: () => Promise<string>;
    uploadMedia?: UploadMedia;
  }>(),
  {
    savedFiles: undefined,
    draftKey: undefined,
    language: 'script',
    sdkTypes: '',
    sdkTypesUnavailable: false,
    testTriggers: () => [],
    initialHistory: undefined,
    history: undefined,
    testRun: undefined,
    previewAction: undefined,
    prebuilt: undefined,
    uploadMedia: undefined,
  },
);

const emit = defineEmits<{ close: [] }>();

// `settings` is the page's own settings form for the widget. `preview` shows the form's values in the preview at
// once; `edited` says they are not saved yet, so Close asks first. `typed` is the code after the first edit, shortly
// after each pause in the typing. `actions` are the host page's own controls in the bar, before Close; `close`
// leaves the editor the way Close does, so unsaved code is asked about first.
defineSlots<{
  actions?: (props: { close: () => void }) => VNode[];
  settings?: (props: {
    preview: (values: JsonObject, edited: boolean) => void;
    typed: EditorFiles | undefined;
  }) => VNode[];
}>();

const FORM_FIELD = 'input, textarea, select, [contenteditable="true"]';
const CODE_EDITOR = '.monaco-editor';

const FIX_LIMIT_MS = 5_000;
const TYPING_PAUSE_MS = 400;

const { t } = useI18n();
const host = inject(editorHostKey, null);
const embedded = host !== null;
const [DefineResult, ReuseResult] = createReusableTemplate();
const [DefineSave, ReuseSave] = createReusableTemplate();
const workspace = useTemplateRef<InstanceType<typeof CodeEditorWorkspace>>('workspace');
const root = useTemplateRef<HTMLElement>('root');
const historyPanel = useTemplateRef<InstanceType<typeof EditorHistory>>('historyPanel');
// Saved event samples (`events/<type>.json`) are no code files: they open as event tabs, and Save joins them back.
const opened = splitSampleFiles(props.files);
const liveMusic = useLiveMusic();
const eventTabs = useEventTabs({
  stock: () => liveStockSamples(props.fireSamples ?? {}, liveMusic.state.value),
  saved: opened.samples,
  settings: props.widget?.settings ?? {},
});
const savedCopy: EditorFiles = props.savedFiles ?? joinSampleFiles(opened.code, opened.samples);
const unsaved = useUnsavedChanges(savedCopy);
const saving = ref<boolean>(false);
const feedback = shallowRef<CompileFeedback>();
const confirming = ref<boolean>(false);

function codeFiles(): EditorFiles {
  return workspace.value?.snapshot() ?? opened.code;
}

function currentFiles(): EditorFiles {
  return joinSampleFiles(codeFiles(), eventTabs.samples());
}

const draft = useCodeDraft({
  key: props.draftKey,
  opened: savedCopy,
  current: currentFiles,
  unsaved,
});

watch(eventTabs.revision, draft.follow);

function restoreDraft(): void {
  const files = draft.restore();

  if (!files) return;

  const restored = splitSampleFiles(files);

  eventTabs.replace(restored.samples);
  workspace.value?.replaceFiles(restored.code);
  draft.follow();
}

const settingsEdited = ref<boolean>(false);

function filesEdited(): boolean {
  return unsaved.hasEdits(currentFiles());
}

function hasEdits(): boolean {
  return settingsEdited.value ||
    eventTabs.invalidTypes().length > 0 ||
    filesEdited();
}

const output = useEditorConsole();
const consoleErrors = computed<number>(() =>
  output.rows.value.filter((row) => row.level === 'error').length);
// A test run sends the files as edited, unsaved edits included; it never saves them.
const testRun = props.testRun
  ? useTestRun(props.testRun, codeFiles, output)
  : undefined;

// A run writes to the console, so the Console tool window comes up under the code, as Run does in WebStorm.
function runTest(): void {
  workspace.value?.showConsole();
  testRun?.start();
}

// With "Strict rules" on, a save fixes the code first. Fixes that fail or take too long never hold up a save.
async function applyFixes(): Promise<void> {
  const tooLong = new Promise<void>((resolve) => {
    setTimeout(resolve, FIX_LIMIT_MS);
  });

  await Promise.race([workspace.value?.fixAll(), tooLong]).catch(console.error);
}

// Only a compile the host accepted makes the sent files the saved ones; a failed compile leaves them unsaved.
async function saveFiles(): Promise<void> {
  if (saving.value) return;

  // Event data that is not a JSON object cannot be saved as a sample (server editor.js requestSave).
  const invalid = eventTabs.invalidTypes();

  if (invalid.length > 0) {
    feedback.value = { ok: false, message: t('codeEditor.labels.eventSampleInvalid', { types: invalid.join(', ') }) };

    return;
  }

  saving.value = true;

  try {
    await applyFixes();
    const files = currentFiles();

    feedback.value = await props.save(files);

    if (feedback.value.ok) {
      unsaved.accept(files);
      draft.saved(files);
      await historyPanel.value?.refresh();
    }
  } finally {
    saving.value = false;
  }
}

// What happens once the viewer has agreed to lose the edits; nothing is pending while the confirm is closed.
let pending: (() => void) | null = null;

function guardClose(proceed: () => void): void {
  if (hasEdits()) {
    pending = proceed;
    confirming.value = true;

    return;
  }

  proceed();
}

function requestClose(): void {
  guardClose(() => emit('close'));
}

function discard(): void {
  const proceed = pending;

  pending = null;
  confirming.value = false;
  draft.drop();
  proceed?.();
}

// Inside another page (the visual editor's code mode) the page owns Close and asks through this guard.
if (host) {
  host.guard.value = guardClose;

  onBeforeUnmount(() => {
    host.guard.value = null;
  });
}

// The phone back button asks to close, the same as Close, so unsaved work is asked about instead of lost.
useBackLayer(ref(true), requestClose);

// An Esc typed into a form field (a search, a test run input) only leaves that field; the code itself is
// a textarea too, inside Monaco, and its Esc does ask to close.
function inFormField(target: EventTarget | null): boolean {
  return target instanceof Element &&
    target.closest(FORM_FIELD) !== null &&
    target.closest(CODE_EDITOR) === null;
}

// An Esc that a layer above already handled (the confirm, a suggestion list) prevented its default.
useEventListener(window, 'keydown', (event) => {
  if (event.key !== 'Escape' || event.defaultPrevented || confirming.value) return;

  // A layer that is open (the settings dialog, a picker's list) takes the Esc; it is not the editor's.
  if (document.querySelector('[data-dismissable-layer]')) return;

  if (inFormField(event.target)) return;

  event.preventDefault();
  requestClose();
});

const rootClass = computed<string>(() =>
  embedded
    ? 'flex size-full min-h-0 flex-col text-foreground outline-none'
    : 'fixed inset-0 z-50 flex flex-col bg-background text-foreground outline-none');

const opener = ref<HTMLElement | null>(null);

onMounted(() => {
  opener.value = document.activeElement instanceof HTMLElement
    ? document.activeElement
    : null;

  root.value?.focus();
});

onBeforeUnmount(() => opener.value?.focus());

// A widget renders in the live preview beside the code; a script runs in the test run panel instead.
const isWidget = contextOf(props.language) === 'widget';
const preview = useTemplateRef<InstanceType<typeof WidgetPreviewPane>>('preview');

// The widget with the settings as the form holds them now, so a rebuild or a reopened preview keeps them.
const shownWidget = shallowRef<EditorWidget | undefined>(props.widget);

function previewSettings(settings: JsonObject, edited: boolean): void {
  settingsEdited.value = edited;

  if (!shownWidget.value) return;

  shownWidget.value = { ...shownWidget.value, settings };
  preview.value?.applySettings(settings);
}

// What the code asks its trigger for, so Run & test offers a field for each; it follows the code as it is typed.
const scriptInputs = shallowRef<ScriptInputs>(inputsOf(opened.code));

function inputsOf(files: EditorFiles): ScriptInputs {
  return readInputs(Object.values(files).join('\n'));
}

const typed = shallowRef<EditorFiles>();
const followTyping = useDebounceFn(() => {
  typed.value = codeFiles();
}, TYPING_PAUSE_MS);

function onEdit(): void {
  draft.follow();

  if (isWidget) {
    preview.value?.schedule();
    void followTyping();

    return;
  }

  scriptInputs.value = inputsOf(codeFiles());
}

function revealInEditor(where: FileLine): void {
  void workspace.value?.reveal(where.file, where.line);
}

/** Fires an event at the previewed widget, as the overlay would deliver it. */
function fire(type: string, data: JsonValue): void {
  preview.value?.fire(type, data);
}

// The event whose data tab was opened from the fire bar, until that tab closes (server setEditingType).
const editingType = ref<string | null>(null);

function editSample(type: string): void {
  editingType.value = type;
  void workspace.value?.reveal(eventTabs.open(type), 1);
}

defineExpose({ log: output.add, fire });
</script>

<template>
  <DefineResult>
    <span
      v-if="feedback"
      role="status"
      data-compile-result
      class="truncate text-sm"
      :class="feedback.ok ? 'text-muted-foreground' : 'text-destructive'"
    >{{ feedback.message }}</span>
  </DefineResult>
  <DefineSave>
    <Button :disabled="saving" data-editor-save @click="saveFiles">
      {{ saving ? $t('codeEditor.labels.compiling') : $t('codeEditor.labels.saveAndCompile') }}
    </Button>
  </DefineSave>
  <div
    ref="root"
    data-own-keys
    :class="rootClass"
    :role="embedded ? undefined : 'dialog'"
    :aria-modal="embedded ? undefined : 'true'"
    :aria-label="props.title"
    tabindex="-1"
    data-code-editor-window
  >
    <!-- Inside the visual editor the page's own bar holds the compile result and Save & Compile. -->
    <Teleport v-if="host?.controls.value" :to="host.controls.value">
      <ReuseResult />
      <ReuseSave />
    </Teleport>
    <!-- The window's own bar is a pill like the editor's icon bars and status bar (owner 2026-12-06: "Make sure
         the frame around follows the same style"). -->
    <header v-if="!embedded" class="mx-2 mt-2 flex items-center gap-3 rounded-full border bg-card py-1.5 pr-1.5 pl-4">
      <h2 class="truncate text-sm font-semibold">{{ props.title }}</h2>
      <span class="flex-1" />
      <ReuseResult />
      <slot name="actions" :close="requestClose" />
      <Button variant="outline" data-editor-close @click="requestClose">
        {{ $t('codeEditor.labels.close') }}
      </Button>
      <ReuseSave />
    </header>
    <InlineNotice
      v-if="draft.stored.value"
      tone="info"
      class="mx-2 mt-2"
      data-draft-banner
    >
      <i18n-t keypath="codeEditor.labels.draftMessage" scope="global">
        <template #time>
          <DateTime :value="draft.stored.value.savedAt" variant="dateTime" />
        </template>
      </i18n-t>
      <span v-if="draft.stale.value" data-draft-stale class="block text-muted-foreground">
        {{ $t('codeEditor.labels.draftStale') }}
      </span>
      <template #action>
        <Button variant="outline" size="sm" data-draft-discard @click="draft.discard()">
          {{ $t('codeEditor.labels.draftDiscard') }}
        </Button>
        <Button size="sm" data-draft-restore @click="restoreDraft">
          {{ $t('codeEditor.labels.draftRestore') }}
        </Button>
      </template>
    </InlineNotice>
    <CodeEditorWorkspace
      ref="workspace"
      class="min-h-0 flex-1"
      :files="opened.code"
      :entry="props.entry"
      :language="props.language"
      :sdk-types="props.sdkTypes"
      :sdk-types-unavailable="props.sdkTypesUnavailable"
      :console-errors="consoleErrors"
      :libraries="props.libraries"
      :build-errors="feedback?.errors"
      :run-errors="testRun?.errors.value"
      :event-tabs="isWidget ? eventTabs : undefined"
      :upload-media="props.uploadMedia"
      :unsaved="unsaved"
      @save="saveFiles"
      @edit="onEdit"
      @fire-event="fire"
      @close-event="editingType = null"
    >
      <template v-if="props.history && props.initialHistory" #sidebar>
        <EditorHistory
          ref="historyPanel"
          class="h-full"
          :initial="props.initialHistory"
          :runner="props.history"
        />
      </template>
      <template v-if="isWidget && $slots.settings" #settings>
        <slot name="settings" :preview="previewSettings" :typed="typed" />
      </template>
      <template v-if="testRun || isWidget" #output>
        <EditorConsole :rows="output.rows.value" />
      </template>
      <template v-if="isWidget" #aside-actions>
        <Button variant="ghost" size="xs" data-preview-refresh @click="preview?.refresh()">
          <RefreshIcon aria-hidden="true" />
          {{ $t('codeEditor.labels.refresh') }}
        </Button>
      </template>
      <template v-if="testRun || isWidget" #output-actions>
        <Button variant="ghost" size="xs" data-console-clear @click="output.clear">
          <ClearIcon aria-hidden="true" />
          {{ $t('codeEditor.labels.consoleClear') }}
        </Button>
      </template>
      <template v-if="isWidget" #aside>
        <WidgetPreviewPane
          ref="preview"
          :entry="props.entry"
          :language="props.language"
          :snapshot="codeFiles"
          :libraries="props.libraries"
          :log="output.add"
          :clear-console="output.clear"
          :widget="shownWidget"
          :fire-samples="props.fireSamples"
          :event-subscriptions="props.eventSubscriptions"
          :preview-action="props.previewAction"
          :prebuilt="props.prebuilt"
          :edited="filesEdited"
          :event-tabs="eventTabs"
          :fire-samples-error="props.fireSamplesError"
          :editing="editingType"
          @reveal="revealInEditor"
          @edit="editSample"
        />
      </template>
      <template v-else-if="testRun" #run>
        <div class="flex flex-col gap-3 p-1" data-test-run-panel>
          <EditorTestRunForm
            v-model:trigger="testRun.input.trigger"
            v-model:role="testRun.input.role"
            v-model:variables="testRun.input.variables"
            v-model:args="testRun.input.args"
            :triggers="props.testTriggers"
            :inputs="scriptInputs"
            :running="testRun.state.value.kind === 'running'"
            @run="runTest"
          />
          <EditorTestRunResult :state="testRun.state.value" />
        </div>
      </template>
    </CodeEditorWorkspace>
    <ConfirmDialog
      v-model:open="confirming"
      :title="$t('codeEditor.labels.unsavedChangesTitle')"
      :description="$t('codeEditor.labels.unsavedChangesBody')"
      :cancel="$t('codeEditor.labels.keepEditing')"
      :action="$t('codeEditor.labels.discardChanges')"
      @confirm="discard"
    />
  </div>
</template>
