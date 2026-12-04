<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The project's files, one row each; the open file is marked. New file and Rename type the path in place
// (server editor.js nameEntry): Enter keeps it, Esc or leaving the field drops it, a taken path is refused there.
// The entry file cannot be renamed or deleted: the bot starts the project from it.
import { ref, type ComponentPublicInstance } from 'vue';
import { useI18n } from 'vue-i18n';
import AddIcon from '~icons/nnz/add';
import EditIcon from '~icons/nnz/edit';
import FileIcon from '~icons/nnz/file-lines';
import TrashIcon from '~icons/nnz/trash';

import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import IconAction from '@/components/layout/IconAction.vue';
import { Input } from '@/components/ui/input';

const props = defineProps<{
  paths: readonly string[];
  active: string;
  entry: string;
  // Each answers the new path, or null when that path is empty or taken.
  create: (path: string) => string | null;
  rename: (from: string, to: string) => string | null;
}>();

const emit = defineEmits<{
  select: [path: string];
  delete: [path: string];
}>();

type Naming = { kind: 'new' } | { kind: 'rename'; path: string };

const { t } = useI18n();
const naming = ref<Naming | null>(null);
const typed = ref<string>('');
const refusal = ref<string>('');
const deleting = ref<string | null>(null);

function startNaming(next: Naming): void {
  naming.value = next;

  typed.value = next.kind === 'rename'
    ? next.path
    : '';

  refusal.value = '';
}

// The name field takes the focus as it appears; it is the only one at a time.
function focusField(field: Element | ComponentPublicInstance | null): void {
  const element = field instanceof Element
    ? field
    : field?.$el;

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

function confirmDelete(): void {
  const path = deleting.value;

  deleting.value = null;

  if (path !== null) {
    emit('delete', path);
  }
}
</script>

<template>
  <nav class="flex min-h-0 flex-col gap-2" :aria-label="$t('codeEditor.labels.explorer')">
    <div class="flex items-center gap-1 pl-2">
      <h2 class="flex-1 pt-1 text-xs font-medium text-muted-foreground">
        {{ $t('codeEditor.labels.explorer') }}
      </h2>
      <IconAction
        :label="$t('codeEditor.labels.newFile')"
        data-editor-new-file
        @click="startNaming({ kind: 'new' })"
      >
        <AddIcon class="size-5" aria-hidden="true" />
      </IconAction>
    </div>
    <ul class="flex min-h-0 flex-col gap-0.5 overflow-y-auto">
      <li v-for="path in paths" :key="path" class="group relative">
        <Input
          v-if="naming?.kind === 'rename' && naming.path === path"
          :ref="focusField"
          v-model="typed"
          class="h-8 text-sm"
          :aria-label="$t('codeEditor.labels.renameFilePath', { path })"
          :aria-invalid="refusal !== '' || undefined"
          data-editor-file-name
          @keydown="onNameKey"
          @blur="stopNaming"
        />
        <template v-else>
          <button
            type="button"
            data-editor-file
            :title="path"
            :aria-current="path === active ? 'page' : undefined"
            class="flex min-h-9 w-full items-center gap-2 rounded-md px-2 py-1.5 text-left text-sm text-muted-foreground transition-colors outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring aria-[current=page]:bg-muted aria-[current=page]:text-foreground"
            @click="emit('select', path)"
          >
            <FileIcon class="size-4 shrink-0" aria-hidden="true" />
            <span class="truncate">{{ path }}</span>
          </button>
          <span
            v-if="path !== entry"
            class="absolute inset-y-0 right-0 hidden items-center bg-muted group-focus-within:flex group-hover:flex"
          >
            <IconAction
              :label="`${$t('codeEditor.labels.rename')} ${path}`"
              data-editor-file-rename
              @click="startNaming({ kind: 'rename', path })"
            >
              <EditIcon class="size-5" aria-hidden="true" />
            </IconAction>
            <IconAction
              :label="`${$t('codeEditor.labels.delete')} ${path}`"
              data-editor-file-delete
              @click="deleting = path"
            >
              <TrashIcon class="size-5" aria-hidden="true" />
            </IconAction>
          </span>
        </template>
        <p v-if="refusal && naming?.kind === 'rename' && naming.path === path" role="alert" class="px-2 pt-1 text-xs text-destructive">
          {{ refusal }}
        </p>
      </li>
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
    <ConfirmDialog
      :open="deleting !== null"
      :title="$t('codeEditor.labels.deleteFileTitle', { path: deleting ?? '' })"
      :action="$t('codeEditor.labels.delete')"
      @update:open="(open: boolean) => { if (!open) deleting = null; }"
      @confirm="confirmDelete"
    />
  </nav>
</template>
