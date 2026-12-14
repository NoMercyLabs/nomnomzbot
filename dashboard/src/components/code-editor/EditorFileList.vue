<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The project's files as a tree, the way an IDE shows them: folders open and close, a row shows only its name,
// indented by depth (file-tree.ts); the open file is marked and its folders open. New file and Rename type the full
// path in place (server editor.js nameEntry): Enter keeps it, Esc or leaving the field drops it, a taken path is
// refused there. The entry file cannot be renamed or deleted: the bot starts the project from it.
import { computed, nextTick, ref, watch, type ComponentPublicInstance } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronDownIcon from '~icons/nnz/chevron-down';
import ChevronRightIcon from '~icons/nnz/chevron-right';
import EditIcon from '~icons/nnz/edit';
import FileIcon from '~icons/nnz/file-lines';
import FolderIcon from '~icons/nnz/folder';
import FolderOpenIcon from '~icons/nnz/folder-open';
import FontIcon from '~icons/nnz/font-increase';
import PictureIcon from '~icons/nnz/picture';
import TrashIcon from '~icons/nnz/trash';
import SoundIcon from '~icons/nnz/volume-two';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import IconAction from '@/components/layout/IconAction.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Input } from '@/components/ui/input';
import { fileTreeRows, foldersOf } from './file-tree';
import { mediaKindOf } from './media-file';

const MEDIA_ICONS = {
  image: PictureIcon,
  audio: SoundIcon,
  font: FontIcon,
} as const;

function iconOf(path: string) {
  const kind = mediaKindOf(path);

  return kind === null
    ? FileIcon
    : MEDIA_ICONS[kind];
}

const props = defineProps<{
  paths: readonly string[];
  active: string;
  entry: string;
  // Each answers the new path, or null when that path is empty or taken.
  create: (path: string) => string | null;
  rename: (from: string, to: string) => string | null;
  adding: boolean;
  // One line per file that could not be added.
  problems: readonly string[];
  // A viewer only: no rename, delete or drop (the visual editor's Code mode).
  readonly?: boolean;
}>();

const emit = defineEmits<{
  select: [path: string];
  delete: [path: string];
  // Files dropped from the computer, with the folder they landed on; '' is the project itself.
  drop: [files: File[], folder: string];
}>();

type Naming = { kind: 'new' } | { kind: 'rename'; path: string };

const { t } = useI18n();
const naming = ref<Naming | null>(null);
const typed = ref<string>('');
const refusal = ref<string>('');
const deleting = ref<string | null>(null);
// The folders the viewer closed; every other folder is open.
const closed = ref<ReadonlySet<string>>(new Set<string>());
const rows = computed(() =>
  fileTreeRows(props.paths, closed.value));

function toggleFolder(path: string): void {
  const next = new Set<string>(closed.value);

  if (!next.delete(path)) {
    next.add(path);
  }

  closed.value = next;
}

// The open file always shows: opening it (from a problem, a definition jump, a new file) opens its folders.
watch(() => props.active, (path) => {
  const next = new Set<string>(closed.value);

  for (const folder of foldersOf(path)) {
    next.delete(folder);
  }

  closed.value = next;
}, { immediate: true });

// The folder under files dragged in from the computer, null while none are: a folder's own row, or the folder of
// the file row under the pointer, as in VS Code.
const dropFolder = ref<string | null>(null);

function folderAt(event: DragEvent): string {
  const row = event.target instanceof Element
    ? event.target.closest<HTMLElement>('[data-drop-folder]')
    : null;

  return row?.dataset.dropFolder ?? '';
}

function onDragOver(event: DragEvent): void {
  if (props.readonly || !event.dataTransfer?.types.includes('Files')) return;

  event.preventDefault();
  // The workspace refuses a drop everywhere else.
  event.stopPropagation();
  event.dataTransfer.dropEffect = 'copy';
  dropFolder.value = folderAt(event);
}

function onDragLeave(event: DragEvent): void {
  const inside = event.currentTarget instanceof Element &&
    event.relatedTarget instanceof Node &&
    event.currentTarget.contains(event.relatedTarget);

  if (!inside) {
    dropFolder.value = null;
  }
}

function onDrop(event: DragEvent): void {
  const files = [...event.dataTransfer?.files ?? []];

  dropFolder.value = null;

  if (files.length === 0) return;

  event.preventDefault();
  emit('drop', files, folderAt(event));
}

// Each level indents by one step of the spacing scale, past the row's own padding.
function indent(depth: number) {
  return { paddingLeft: `calc(var(--s2) + ${depth} * var(--s3))` } as const satisfies { paddingLeft: string };
}

function startNaming(next: Naming): void {
  naming.value = next;

  typed.value = next.kind === 'rename'
    ? next.path
    : '';

  refusal.value = '';
}

// The name field takes the focus as it appears; it is the only one at a time. Vue hands over the New file field
// before its row is on the page, where a focus does nothing, so this waits for the page.
async function focusField(field: Element | ComponentPublicInstance | null): Promise<void> {
  const element = field instanceof Element
    ? field
    : field?.$el;

  await nextTick();

  if (element instanceof HTMLInputElement && document.activeElement !== element) {
    element.focus();
  }
}

function stopNaming(): void {
  naming.value = null;
  refusal.value = '';
}

function commitName(): void {
  const current = naming.value;

  if (!current) return;

  if (current.kind === 'rename' && typed.value.trim() === current.path) {
    stopNaming();

    return;
  }

  const path = current.kind === 'new'
    ? props.create(typed.value)
    : props.rename(current.path, typed.value);

  if (path === null) {
    refusal.value = typed.value.trim() === ''
      ? ''
      : t('codeEditor.labels.fileExists', { path: typed.value.trim() });

    if (refusal.value === '') {
      stopNaming();
    }

    return;
  }

  stopNaming();
}

function onNameKey(event: KeyboardEvent): void {
  if (event.key === 'Enter') {
    event.preventDefault();
    commitName();
  } else if (event.key === 'Escape') {
    event.preventDefault();
    stopNaming();
  }
}

// The Project tool window's header holds the New file button; it opens the name field here.
defineExpose({ startNew: () => startNaming({ kind: 'new' }) });

function confirmDelete(): void {
  const path = deleting.value;

  deleting.value = null;

  if (path !== null) {
    emit('delete', path);
  }
}
</script>

<template>
  <!-- As tall as its tool window, so the empty room under the files takes a drop too. -->
  <nav
    class="flex min-h-full flex-col gap-2 rounded-md"
    :class="dropFolder === '' && 'bg-muted'"
    :aria-label="$t('codeEditor.labels.explorer')"
    :aria-busy="adding"
    data-editor-files
    @dragover="onDragOver"
    @dragleave="onDragLeave"
    @drop="onDrop"
  >
    <ul class="flex flex-col gap-0.5">
      <template v-for="row in rows" :key="`${row.kind}:${row.path}`">
        <li
          v-if="row.kind === 'folder'"
          class="rounded-md"
          :class="dropFolder === row.path && 'bg-muted'"
          :data-drop-folder="row.path"
        >
          <button
            type="button"
            data-editor-folder
            :title="row.path"
            :aria-expanded="row.open"
            :style="indent(row.depth)"
            class="flex min-h-9 w-full items-center gap-1.5 rounded-md py-1.5 pr-2 text-left text-sm text-muted-foreground transition-colors outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
            @click="toggleFolder(row.path)"
          >
            <ChevronDownIcon v-if="row.open" class="size-4 shrink-0" aria-hidden="true" />
            <ChevronRightIcon v-else class="size-4 shrink-0" aria-hidden="true" />
            <FolderOpenIcon v-if="row.open" class="size-4 shrink-0" aria-hidden="true" />
            <FolderIcon v-else class="size-4 shrink-0" aria-hidden="true" />
            <span class="truncate">{{ row.name }}</span>
          </button>
        </li>
        <li
          v-else
          class="group flex flex-wrap items-center rounded-md hover:bg-muted"
          :data-drop-folder="foldersOf(row.path).at(-1) ?? ''"
        >
          <Input
            v-if="naming?.kind === 'rename' && naming.path === row.path"
            :ref="focusField"
            v-model="typed"
            class="h-8 basis-full text-sm"
            :aria-label="$t('codeEditor.labels.renameFilePath', { path: row.path })"
            :aria-invalid="refusal !== '' || undefined"
            data-editor-file-name
            @keydown="onNameKey"
            @blur="stopNaming"
          />
          <template v-else>
            <button
              type="button"
              data-editor-file
              :title="row.path"
              :aria-current="row.path === active ? 'page' : undefined"
              :style="indent(row.depth)"
              class="flex min-h-9 min-w-0 flex-1 items-center gap-1.5 rounded-md py-1.5 pr-2 text-left text-sm text-muted-foreground transition-colors outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring aria-[current=page]:bg-muted aria-[current=page]:text-foreground"
              @click="emit('select', row.path)"
            >
              <!-- The chevron's place, so a file's icon lines up under its sibling folders' icons. -->
              <span class="size-4 shrink-0" aria-hidden="true" />
              <component :is="iconOf(row.path)" class="size-4 shrink-0" aria-hidden="true" />
              <span class="truncate">{{ row.name }}</span>
            </button>
            <span
              v-if="row.path !== entry && !readonly"
              class="hidden shrink-0 items-center group-focus-within:flex group-hover:flex"
            >
              <IconAction
                :label="`${$t('codeEditor.labels.rename')} ${row.path}`"
                data-editor-file-rename
                @click="startNaming({ kind: 'rename', path: row.path })"
              >
                <EditIcon class="size-5" aria-hidden="true" />
              </IconAction>
              <IconAction
                :label="`${$t('codeEditor.labels.delete')} ${row.path}`"
                data-editor-file-delete
                @click="deleting = row.path"
              >
                <TrashIcon class="size-5" aria-hidden="true" />
              </IconAction>
            </span>
          </template>
          <p
            v-if="refusal && naming?.kind === 'rename' && naming.path === row.path"
            role="alert"
            class="basis-full px-2 pt-1 text-xs text-destructive"
          >
            {{ refusal }}
          </p>
        </li>
      </template>
      <li v-if="naming?.kind === 'new'">
        <Input
          :ref="focusField"
          v-model="typed"
          class="h-8 text-sm"
          :placeholder="$t('codeEditor.labels.newFilePath')"
          :aria-label="$t('codeEditor.labels.newFilePath')"
          :aria-invalid="refusal !== '' || undefined"
          data-editor-file-name
          @keydown="onNameKey"
          @blur="stopNaming"
        />
        <p v-if="refusal" role="alert" class="px-2 pt-1 text-xs text-destructive">{{ refusal }}</p>
      </li>
    </ul>
    <p v-if="adding" role="status" class="m-0 px-2 text-xs text-muted-foreground">
      {{ $t('codeEditor.labels.addingFiles') }}
    </p>
    <InlineNotice v-for="problem in problems"
                  :key="problem"
                  tone="error"
                  compact
                  class="px-2"
    >
      {{ problem }}
    </InlineNotice>
    <p v-if="!readonly" class="m-0 mt-auto px-2 py-1 text-xs text-muted-foreground">
      {{ $t('codeEditor.labels.dropFilesHint') }}
    </p>
    <ConfirmDialog
      :open="deleting !== null"
      :title="$t('codeEditor.labels.deleteFileTitle', { path: deleting ?? '' })"
      :action="$t('codeEditor.labels.delete')"
      @update:open="(open: boolean) => { if (!open) deleting = null; }"
      @confirm="confirmDelete"
    />
  </nav>
</template>
