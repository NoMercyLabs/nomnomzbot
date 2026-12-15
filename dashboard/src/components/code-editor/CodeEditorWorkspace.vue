<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The code editor workspace, laid out as tool windows the way WebStorm and Rider are (Stoney, 2026-12-06): an icon
// stripe on each edge opens one tool window per side, flush against the editor, and a status bar runs underneath.
// Below md the editor fills the screen and a bottom icon bar shows one tool window at a time instead. The window
// around it (CodeEditorWindow) owns Save & Compile; Ctrl+S here asks it to save.
import { useEventListener } from '@vueuse/core';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import {
  type ComponentPublicInstance,
  computed,
  inject,
  nextTick,
  onScopeDispose,
  ref,
  useSlots,
  useTemplateRef,
  watch,
} from 'vue';
import { useI18n } from 'vue-i18n';
import ErrorIcon from '~icons/nnz/alert-circle';
import AlertIcon from '~icons/nnz/alert-triangle';
import SdkIcon from '~icons/nnz/book-open';
import HistoryIcon from '~icons/nnz/clock-backward';
import CodeIcon from '~icons/nnz/code';
import PreviewIcon from '~icons/nnz/eye';
import RunIcon from '~icons/nnz/flask';
import ProjectIcon from '~icons/nnz/folder-tree';
import AddIcon from '~icons/nnz/add';
import SearchToolIcon from '~icons/nnz/search-magnifying-glass';
import SettingsToolIcon from '~icons/nnz/settings-fader';
import ConsoleIcon from '~icons/nnz/terminal';
import UploadIcon from '~icons/nnz/upload';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import IconAction from '@/components/layout/IconAction.vue';
import { Button } from '@/components/ui/button';
import { useNarrowScreen, useWidth } from '@/composables/useLayout';
import type { BuildError, EditorFiles } from '@/composables/useEditorBridge';
import { keysOf, merge, oneOf } from '@/lib/array';
import type { JsonValue } from '@/lib/json';
import EventTabBar from './fire/EventTabBar.vue';
import type { EventTabs } from './fire/useEventTabs';
import { editorHostKey } from './editorHost';
import EditorFileList from './EditorFileList.vue';
import EditorProblems from './EditorProblems.vue';
import EditorSearch from './EditorSearch.vue';
import EditorSettingsDialog from './EditorSettingsDialog.vue';
import EditorSdkReference from './EditorSdkReference.vue';
import EditorTabs from './EditorTabs.vue';
import SplitHandle from './SplitHandle.vue';
import ToolStripe from './ToolStripe.vue';
import ToolWindow from './ToolWindow.vue';
import MediaFileView from './MediaFileView.vue';
import { CODE_ACCEPT, contextOf } from './editor-languages';
import type { EditorLibrary } from './library-files';
import { MEDIA_ACCEPT, mediaKindOf, mediaLink } from './media-file';
import { useAddFiles, type UploadMedia } from './useAddFiles';
import { TEST_RUN_MARKER_OWNER, useCompileMarkers } from './useCompileMarkers';
import { useEditorSettings, useEditorViewOptions } from './useEditorViewOptions';
import { useMonacoEditor } from './useMonacoEditor';
import { useVimMode } from './useVimMode';
import { useMonacoTheme } from './useMonacoTheme';
import { useOpenTabs } from './useOpenTabs';
import type { UnsavedChanges } from './useUnsavedChanges';
import { useSplitter } from './useSplitter';
import { useTextSuggestions } from './useTextSuggestions';
import { type PhoneView, type ToolEntry, type ToolId, type ToolSide, useToolWindows } from './useToolWindows';
import { cleanPath, useWorkspaceModels } from './useWorkspaceModels';
import { useStrictRules } from './useStrictRules';
import { useWorkspaceProblems, type Problem } from './useWorkspaceProblems';
import {
  defaultLanguageSetup,
  languageSetupKey,
  libraryDeclarations,
  sdkDeclarations,
} from './workspace-language';

const props = defineProps<{
  files: EditorFiles;
  entry: string;
  language: string;
  sdkTypes: string;
  sdkTypesUnavailable: boolean;
  // The channel's libraries, so `@lib/<slug>` imports are typed.
  libraries?: readonly EditorLibrary[];
  // The errors of the last compile result; a new result replaces them.
  buildErrors?: readonly BuildError[];
  // The line the last test run threw on; a clean run clears it, a build result never does.
  runErrors?: readonly BuildError[];
  // The JSON tabs of edited event samples (a widget only); they sit among the file tabs.
  eventTabs?: EventTabs;
  // The console's error rows, shown as a count on the Console icon, so an error in a closed Console is still seen.
  consoleErrors?: number;
  // Stores an image or sound dropped into the project; missing where the code cannot import one.
  uploadMedia?: UploadMedia;
  // The saved baseline; the tab of a file that differs from it shows a dot.
  unsaved?: UnsavedChanges;
}>();

const emit = defineEmits<{
  save: [];
  edit: [];
  fireEvent: [type: string, data: JsonValue];
  closeEvent: [];
}>();

// Monaco's own part for snippets; its typings leave it out.
type SnippetController = monaco.editor.IEditorContribution & { insert: (snippet: string) => void };

const setupLanguage = inject(languageSetupKey, defaultLanguageSetup);
const languageContext = contextOf(props.language);
// The setup registers the languages before its first await, so the models made next get them.
const declarations = Object.assign(
  sdkDeclarations(props.sdkTypes, languageContext),
  libraryDeclarations(props.libraries ?? []),
);
const languageServices = setupLanguage(declarations, languageContext);

onScopeDispose(() => {
  void languageServices.then((services) => services.dispose());
});

const settings = useEditorSettings();

useMonacoTheme(settings.theme);

// Every keystroke in any file, and every added, renamed or deleted file: the preview rebuilds from them, and the
// Search tool window searches again.
const revision = ref<number>(0);
const models = useWorkspaceModels(monaco, props.files, () => {
  revision.value++;
  emit('edit');
});
// Every file of the workspace, opened or not: Problems checks them all.
const allPaths = computed<readonly string[]>(() =>
  merge(models.paths.value, props.eventTabs?.paths.value ?? []));

function modelAt(path: string): monaco.editor.ITextModel | undefined {
  return models.modelOf(path) ?? props.eventTabs?.modelOf(path);
}

useTextSuggestions({
  services: languageServices,
  models: () => models.paths.value.flatMap((path) => models.modelOf(path) ?? []),
  revision: () => revision.value,
});

const strictRules = useStrictRules({
  models: () => models.paths.value.flatMap((path) => models.modelOf(path) ?? []),
  revision: () => revision.value,
}, settings.strictRules);

const problems = useWorkspaceProblems({ paths: () => allPaths.value, modelOf: modelAt });
const showBuildErrors = useCompileMarkers(models, props.entry);

const showRunErrors = useCompileMarkers(models, props.entry, TEST_RUN_MARKER_OWNER);

watch(() => props.buildErrors, (errors) =>
  showBuildErrors(errors));

watch(() => props.runErrors, (errors) =>
  showRunErrors(errors));

const active = ref<string>(models.modelOf(props.entry)
  ? props.entry
  : models.paths.value[0] ?? '');
// Read through `revision` (every edit) and `saves` (a save moves the baseline), so a dot follows both.
const dirtyPaths = computed<readonly string[]>(() => {
  void revision.value;
  void props.unsaved?.saves.value;

  return props.unsaved?.dirtyPaths(models.snapshot()) ?? [];
});
const tabs = useOpenTabs(active, () => allPaths.value);
const host = useTemplateRef<HTMLElement>('host');
const editor = useMonacoEditor(host, () => modelAt(active.value), () =>
  emit('save'));

useEditorViewOptions(editor, settings);

const vimStatus = useTemplateRef<HTMLElement>('vimStatus');

useVimMode(editor, settings.vim, vimStatus);

// The widths the viewer drags the side panels to; the next open of the editor keeps them.
const sidebar = useSplitter({
  key: 'nnz.editor.sidebarWidth',
  initial: 280,
  min: 180,
  max: 480,
  side: 'left',
});
// The tool bars, handles and gaps beside the panels.
const EDITOR_CHROME = 140;
// The preview may take all the room the left panel leaves, over the code too (owner 2026-12-07: "it should also not
// be restricted in the width"). The room is the workspace's own width, so inside another page it is that page's
// share, not the window's.
const frame = useTemplateRef<HTMLElement>('frame');
const frameWidth = useWidth(frame);
const ASIDE_MIN = 260;
const asideLimit = computed<number>(() => Math.max(
  ASIDE_MIN,
  frameWidth.value - EDITOR_CHROME - (leftOpen.value
    ? sidebar.width.value
    : 0),
));
const asideSplit = useSplitter({
  key: 'nnz.editor.asideWidth',
  initial: 360,
  min: ASIDE_MIN,
  max: () => asideLimit.value,
  side: 'right',
});
const bottomSplit = useSplitter({
  key: 'nnz.editor.bottomHeight',
  initial: 200,
  min: 96,
  max: 640,
  side: 'bottom',
});

const { t } = useI18n();
const slots = useSlots();
const narrow = useNarrowScreen();
const windows = useToolWindows(inject(editorHostKey, null)
  ? 'embedded'
  : 'editor');

const errorCount = computed<number>(() =>
  problems.value.filter((problem) => problem.severity === 'error').length);
const warningCount = computed<number>(() =>
  problems.value.filter((problem) => problem.severity === 'warning').length);

function toolEntry(id: ToolId, label: string, tooltip: string, icon: ToolEntry['icon'], badge?: number) {
  return {
    id,
    label: t(label),
    tooltip: t(tooltip),
    icon,
    badge,
  } as const satisfies ToolEntry;
}

// The tool windows this file offers: History only with a saved project, the SDK only with its types, Run & test
// (a script), the Console and the preview (a widget) only when the window around fills them.
const leftTools = computed<ToolEntry[]>(() => [
  toolEntry('project', 'codeEditor.labels.explorer', 'codeEditor.labels.explorerTooltip', ProjectIcon),
  toolEntry('search', 'codeEditor.labels.search', 'codeEditor.labels.searchTooltip', SearchToolIcon),
  ...(slots.run
    ? [toolEntry('run', 'codeEditor.labels.runAndTest', 'codeEditor.labels.runAndTestTooltip', RunIcon)]
    : []),
  ...(slots.settings
    ? [toolEntry('settings', 'codeEditor.labels.widgetSettings', 'codeEditor.labels.widgetSettingsTooltip', SettingsToolIcon)]
    : []),
  ...(props.sdkTypesUnavailable
    ? []
    : [toolEntry('sdk', 'codeEditor.labels.sdk', 'codeEditor.labels.sdkTooltip', SdkIcon)]),
  ...(slots.sidebar
    ? [toolEntry('history', 'codeEditor.labels.history', 'codeEditor.labels.historyTooltip', HistoryIcon)]
    : []),
]);
const bottomTools = computed<ToolEntry[]>(() => [
  toolEntry('problems', 'codeEditor.labels.problems', 'codeEditor.labels.problemsTooltip', ErrorIcon, errorCount.value),
  ...(slots.output
    ? [toolEntry('console', 'codeEditor.labels.consoleTitle', 'codeEditor.labels.consoleTooltip', ConsoleIcon, props.consoleErrors)]
    : []),
]);
const rightTools = computed<ToolEntry[]>(() =>
  slots.aside
    ? [toolEntry('aside', 'codeEditor.labels.widgetPreview', 'codeEditor.labels.previewTooltip', PreviewIcon)]
    : []);
const allTools = computed<readonly ToolEntry[]>(() =>
  merge(leftTools.value, bottomTools.value, rightTools.value));

function toolOf(id: ToolId | null): ToolEntry | undefined {
  return allTools.value.find((tool) => tool.id === id);
}

// The open left window is remembered for every file. One this file does not offer (Run & test, in a widget) gives
// way to the files, so the side never opens empty.
if (windows.left.value !== null && toolOf(windows.left.value) === undefined) {
  windows.left.value = 'project';
}

// The tool windows on screen with the grid area each takes: one per side on a wide screen, on a phone the one the
// bottom bar picked, over the editor.
const shown = computed<{ tool: ToolEntry; area: ToolSide | 'main' }[]>(() => {
  if (narrow.value) {
    const picked = toolOf(windows.phone.value === 'editor'
      ? null
      : windows.phone.value);

    return picked
      ? [{ tool: picked, area: 'main' }]
      : [];
  }

  return (['left', 'right', 'bottom'] as const).flatMap((side) => {
    const tool = toolOf(windows[side].value);

    return tool
      ? [{ tool, area: side }]
      : [];
  });
});

const leftOpen = computed<boolean>(() => shown.value.some((window) => window.area === 'left'));
const rightOpen = computed<boolean>(() => shown.value.some((window) => window.area === 'right'));
const bottomOpen = computed<boolean>(() => shown.value.some((window) => window.area === 'bottom'));

// The grid's tracks follow the open windows: a closed side takes no room.
const gridStyle = computed(() => {
  if (narrow.value) {
    return {
      gridTemplateAreas: '"main" "bar"',
      gridTemplateColumns: 'minmax(0, 1fr)',
      gridTemplateRows: 'minmax(0, 1fr) auto',
    };
  }

  return {
    gridTemplateAreas: '"left lh main rh right" "bh bh bh bh bh" "bottom bottom bottom bottom bottom"',
    gridTemplateColumns: `${leftOpen.value
      ? `${sidebar.width.value}px`
      : '0px'} auto minmax(0, 1fr) auto ${rightOpen.value
      ? `${Math.min(asideSplit.width.value, asideSplit.max())}px`
      : '0px'}`,
    gridTemplateRows: `minmax(0, 1fr) auto ${bottomOpen.value
      ? `${bottomSplit.width.value}px`
      : '0px'}`,
  };
});

const phoneViews = computed<{
  id: PhoneView;
  label: string;
  icon: ToolEntry['icon'];
  badge?: number;
}[]>(() => [
  {
    id: 'editor',
    label: t('codeEditor.labels.editorView'),
    icon: CodeIcon,
  },
  ...allTools.value.map((tool) => ({
    id: tool.id,
    label: tool.label,
    icon: tool.icon,
    badge: tool.badge,
  })),
]);

// The shortcuts the stripe's tooltips name. None is a key the code editor binds itself (Ctrl+Shift+K deletes a
// line), so each works with the cursor in the code too. They listen on the window, so they work wherever focus is.
const SHORTCUTS = {
  E: 'project',
  F: 'search',
  X: 'settings',
  U: 'sdk',
  H: 'history',
  M: 'problems',
  Y: 'console',
  // A script runs, a widget previews: one key for trying out the code.
  D: slots.run
    ? 'run'
    : 'aside',
} as const satisfies Record<string, ToolId>;

// Alt+Z, as in VS Code. The key's place and not its letter: Option+Z types another letter on a Mac.
function isWrapKey(event: KeyboardEvent): boolean {
  return event.altKey && event.code === 'KeyZ' &&
    !event.ctrlKey && !event.metaKey && !event.shiftKey;
}

function onShortcut(event: KeyboardEvent): void {
  if (isWrapKey(event)) {
    event.preventDefault();
    settings.wrap.value = !settings.wrap.value;

    return;
  }

  if (!(event.ctrlKey || event.metaKey) || !event.shiftKey) return;

  const key = oneOf(keysOf(SHORTCUTS), event.key.toUpperCase());

  if (key === undefined || toolOf(SHORTCUTS[key]) === undefined) return;

  event.preventDefault();
  windows.toggle(SHORTCUTS[key]);
}

useEventListener(window, 'keydown', onShortcut);

// The cursor's line and column, for the status bar.
const cursor = ref<{ line: number; column: number }>({ line: 1, column: 1 });

watch(editor, (instance) => {
  instance?.onDidChangeCursorPosition((change) => {
    cursor.value = { line: change.position.lineNumber, column: change.position.column };
  });
});

// The file list sits in a v-for of tool windows, so a function ref keeps the one instance.
const fileList = ref<InstanceType<typeof EditorFileList> | null>(null);

function keepFileList(instance: Element | ComponentPublicInstance | null): void {
  fileList.value = instance as InstanceType<typeof EditorFileList> | null;
}

function hide(id: ToolId): void {
  if (narrow.value) {
    windows.show('editor');

    return;
  }

  windows.toggle(id);
}

// On a phone a picked file, match or problem takes the screen back to the code.
function toEditorOnPhone(): void {
  if (narrow.value) {
    windows.show('editor');
  }
}

function openFile(path: string): void {
  active.value = path;
  toEditorOnPhone();
}

function goTo(path: string, line: number, column: number): void {
  toEditorOnPhone();
  void revealAt(path, line, column);
}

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

function reveal(problem: Problem): void {
  goTo(problem.path, problem.line, problem.column);
}

// Insert in the SDK reference puts the snippet at the cursor, in place of the selection; Tab goes through its inputs.
function insertSnippet(snippet: string): void {
  editor.value?.focus();

  editor.value
    ?.getContribution<SnippetController>('snippetController2')
    ?.insert(snippet);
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

  if (renamed !== null) {
    tabs.rename(from, renamed);
  }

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

const addFiles = useAddFiles({
  has: (path) => models.modelOf(path) !== undefined,
  put: models.put,
  upload: () => props.uploadMedia,
  added: (path) => {
    active.value = path;
  },
});

function dropFiles(files: readonly File[], folder: string): void {
  void addFiles.add(files.map((file) => ({ path: cleanPath(`${folder}/${file.name}`), file })));
}

// The Add files button has no drop place, so pictures and sounds go to assets/ and code to the project itself.
const filePicker = useTemplateRef<HTMLInputElement>('filePicker');
const pickable = computed<string>(() =>
  props.uploadMedia
    ? `${CODE_ACCEPT},${MEDIA_ACCEPT}`
    : CODE_ACCEPT);

function pickFiles(event: Event): void {
  const input = event.target as HTMLInputElement;

  void addFiles.add([...input.files ?? []].map((file) => ({
    path: mediaKindOf(file.name) === null
      ? file.name
      : `assets/${file.name}`,
    file,
  })));

  input.value = '';
}

// A file dropped beside the file tree would make the browser leave the page for it, and the edits with it.
function refuseDrop(event: DragEvent): void {
  if (!event.dataTransfer?.types.includes('Files')) return;

  event.preventDefault();
  event.dataTransfer.dropEffect = 'none';
}

useEventListener(window, 'dragover', refuseDrop);
useEventListener(window, 'drop', refuseDrop);

// The image or sound in view, null on a code file.
const media = computed(() => {
  // Read so a replaced file shows its new picture.
  void revision.value;

  const kind = mediaKindOf(active.value);

  return kind === null
    ? null
    : { kind, link: mediaLink(modelAt(active.value)?.getValue() ?? '') };
});

const codePaths = computed<readonly string[]>(() =>
  models.paths.value.filter((path) => mediaKindOf(path) === null));

// A test run opens the Console under the code; on a phone the run panel stays in view with its result.
function showConsole(): void {
  if (!narrow.value) {
    windows.open('console');
  }
}

/** Makes the project exactly these files (a restored draft); a changed file keeps its undo steps. */
function replaceFiles(files: EditorFiles): void {
  models.paths.value
    .filter((path) => !(path in files))
    .forEach(deleteFile);

  Object.entries(files)
    .filter(([path, text]) => models.modelOf(path)?.getValue() !== text)
    .forEach(([path, text]) => models.put(path, text));
}

defineExpose({
  snapshot: models.snapshot,
  replaceFiles,
  reveal: revealAt,
  showConsole,
  fixAll: strictRules.fixAll,
});
</script>

<template>
  <div
    ref="frame"
    class="flex h-full min-h-0 gap-2 bg-background p-2 text-foreground"
    data-code-editor-workspace
  >
    <ToolStripe
      v-if="!narrow"
      side="left"
      :windows="windows"
      :top="leftTools"
      :bottom="bottomTools"
    />
    <div class="flex min-w-0 flex-1 flex-col gap-2">
      <!-- The bot's card look, the one people liked: the editor and each tool window are bordered cards on the
           page background, the resize handles are the gaps between them, and the icon bars and the status bar
           are pills beside them (owner 2026-12-06: one big slab was an overcorrection). The card padding also
           keeps Monaco's canvases out of the round corner: a clipped canvas paints the cut-off corner white. -->
      <div class="grid min-h-0 flex-1" :style="gridStyle">
        <main
          class="flex min-h-0 min-w-0 flex-col gap-2 rounded-xl border bg-card p-2"
          style="grid-area: main"
          data-editor-main
        >
          <p
            v-if="sdkTypesUnavailable"
            role="status"
            data-sdk-types-notice
            class="flex items-center gap-2 rounded-md border px-3 py-2 text-sm"
          >
            <AlertIcon class="size-4 shrink-0 text-warning" aria-hidden="true" />
            {{ $t('codeEditor.labels.sdkTypesNotice') }}
          </p>
          <EditorTabs
            v-model="active"
            :paths="tabs.paths.value"
            :closable="tabs.canClose.value"
            :dirty-paths="dirtyPaths"
            @close="tabs.close"
          />
          <EventTabBar
            v-if="eventType !== null"
            :type="eventType"
            :can-fire="canFire"
            @fire="fireEventTab"
            @reset="resetEventTab"
            @close="closeEventTab"
          />
          <!-- monaco-component carries Monaco's color variables to its right-click menu, which it draws in a
               shadow root beside the editor, outside .monaco-editor (it showed with no background). -->
          <div
            v-show="media === null"
            ref="host"
            class="monaco-component min-h-0 flex-1 overflow-hidden rounded-md"
            data-editor-host
          />
          <MediaFileView
            v-if="media"
            class="flex-1"
            :path="active"
            :kind="media.kind"
            :link="media.link"
          />
          <div class="flex items-center justify-end gap-1" data-editor-view-options>
            <!-- The vim mode line (NORMAL, INSERT, a typed command); monaco-vim writes into it. -->
            <span
              v-show="settings.vim.value"
              ref="vimStatus"
              class="mr-auto truncate px-2 font-mono text-xs text-muted-foreground"
              data-vim-status
            />
            <EditorSettingsDialog />
          </div>
        </main>
        <SplitHandle
          v-if="leftOpen"
          style="grid-area: lh"
          :splitter="sidebar"
          :label="$t('codeEditor.labels.resizeSidebar')"
        />
        <SplitHandle
          v-if="rightOpen"
          style="grid-area: rh"
          :splitter="asideSplit"
          :label="$t('codeEditor.labels.resizePanel')"
        />
        <SplitHandle
          v-if="bottomOpen"
          style="grid-area: bh"
          :splitter="bottomSplit"
          :label="$t('codeEditor.labels.resizeBottom')"
        />
        <!-- Each open tool window once, in the grid area of its side; on a phone over the editor. -->
        <ToolWindow
          v-for="pane in shown"
          :key="pane.tool.id"
          :title="pane.tool.label"
          :style="{ gridArea: pane.area }"
          :class="pane.area === 'main' && 'z-10'"
          :data-tool-window="pane.tool.id"
          :data-editor-sidebar="pane.area === 'left' || undefined"
          :data-editor-aside="pane.tool.id === 'aside' || undefined"
          @hide="hide(pane.tool.id)"
        >
          <template #actions>
            <IconAction
              v-if="pane.tool.id === 'project'"
              :label="$t('codeEditor.labels.addFiles')"
              :disabled="addFiles.adding.value"
              data-editor-add-files
              @click="filePicker?.click()"
            >
              <UploadIcon class="size-5" aria-hidden="true" />
            </IconAction>
            <IconAction
              v-if="pane.tool.id === 'project'"
              :label="$t('codeEditor.labels.newFile')"
              data-editor-new-file
              @click="fileList?.startNew()"
            >
              <AddIcon class="size-5" aria-hidden="true" />
            </IconAction>
            <slot v-if="pane.tool.id === 'console'" name="output-actions" />
            <slot v-if="pane.tool.id === 'aside'" name="aside-actions" />
          </template>
          <EditorFileList
            v-if="pane.tool.id === 'project'"
            :ref="keepFileList"
            :paths="models.paths.value"
            :active="active"
            :entry="props.entry"
            :create="createFile"
            :rename="renameFile"
            :adding="addFiles.adding.value"
            :problems="addFiles.problems.value"
            @select="openFile"
            @delete="deleteFile"
            @drop="dropFiles"
          />
          <EditorSearch
            v-else-if="pane.tool.id === 'search'"
            :paths="codePaths"
            :model-of="models.modelOf"
            :revision="revision"
            @reveal="goTo"
          />
          <EditorSdkReference
            v-else-if="pane.tool.id === 'sdk'"
            :sdk-types="sdkTypes"
            @insert="insertSnippet"
          />
          <slot v-else-if="pane.tool.id === 'run'" name="run" />
          <slot v-else-if="pane.tool.id === 'settings'" name="settings" />
          <slot v-else-if="pane.tool.id === 'history'" name="sidebar" />
          <EditorProblems
            v-else-if="pane.tool.id === 'problems'"
            :problems="problems"
            :fixable="strictRules.fixable.value"
            @fix="strictRules.fixAll()"
            @reveal="reveal"
          />
          <slot v-else-if="pane.tool.id === 'console'" name="output" />
          <slot v-else-if="pane.tool.id === 'aside'" name="aside" />
        </ToolWindow>
        <!-- On a phone: the editor and every tool window, one at a time, from a bar at the bottom. -->
        <nav
          v-if="narrow"
          class="mt-2 flex items-stretch justify-around rounded-full border bg-card p-1"
          style="grid-area: bar"
          :aria-label="$t('codeEditor.labels.toolWindows')"
          data-tool-bar
        >
          <Button
            v-for="view in phoneViews"
            :key="view.id"
            :variant="windows.phone.value === view.id ? 'secondary' : 'ghost'"
            class="relative size-11! min-w-0 flex-1 px-0!"
            :aria-label="view.label"
            :title="view.label"
            :aria-pressed="windows.phone.value === view.id"
            :data-tool="view.id"
            @click="windows.show(view.id)"
          >
            <!-- Icons only: eight names never fit a phone's width; the open view names itself in its header. -->
            <component :is="view.icon" class="size-5" aria-hidden="true" />
            <span
              v-if="view.badge"
              class="absolute top-1 right-1 min-w-4 rounded-full bg-destructive px-1 text-[10px]/4 font-medium text-destructive-foreground"
            >{{ view.badge }}</span>
          </Button>
        </nav>
      </div>
      <!-- The status bar, as in WebStorm, as a pill: the problem count opens Problems; the cursor place. The editor
           settings stay in the code card, where people found them. -->
      <footer
        class="flex h-8 shrink-0 items-center gap-3 rounded-full border bg-card px-3 text-xs text-muted-foreground"
        data-editor-status
      >
        <button
          type="button"
          class="flex items-center gap-1.5 rounded-sm px-1 outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          data-status-problems
          @click="windows.open('problems')"
        >
          <ErrorIcon class="size-3.5" :class="errorCount > 0 && 'text-destructive'" aria-hidden="true" />
          {{ errorCount }}
          <AlertIcon class="size-3.5" :class="warningCount > 0 && 'text-warning'" aria-hidden="true" />
          {{ warningCount }}
        </button>
        <span class="flex-1" />
        <span data-status-cursor>{{ $t('codeEditor.labels.cursorPosition', cursor) }}</span>
      </footer>
    </div>
    <ToolStripe
      v-if="!narrow && rightTools.length > 0"
      side="right"
      :windows="windows"
      :top="rightTools"
    />
    <input
      ref="filePicker"
      type="file"
      multiple
      class="hidden"
      tabindex="-1"
      :accept="pickable"
      :aria-label="$t('codeEditor.labels.addFiles')"
      data-editor-file-picker
      @change="pickFiles"
    >
    <ConfirmDialog
      :open="addFiles.replacing.value.length > 0 && !addFiles.adding.value"
      :title="$t('codeEditor.labels.replaceFilesTitle', { paths: addFiles.replacing.value.map((next) => next.path).join(', ') })"
      :action="$t('codeEditor.labels.replace')"
      @update:open="(open: boolean) => { if (!open) addFiles.cancelReplace(); }"
      @confirm="addFiles.confirmReplace"
    />
  </div>
</template>
