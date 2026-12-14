<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Code mode's main view: the file picked in the file panel (useWidgetFiles), read only. A picture, sound or font
// shows as the code editor shows it.
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { computed, onBeforeUnmount, shallowRef, useTemplateRef, watch } from 'vue';

import type { Widget } from '@/api/widgets';
import MediaFileView from '@/components/code-editor/MediaFileView.vue';
import { monacoLanguageOf } from '@/components/code-editor/editor-languages';
import { mediaKindOf, mediaLink } from '@/components/code-editor/media-file';
import { useEditorSettings } from '@/components/code-editor/useEditorViewOptions';
import { useMonacoEditor } from '@/components/code-editor/useMonacoEditor';
import { useMonacoTheme } from '@/components/code-editor/useMonacoTheme';
import EmptyState from '@/components/layout/EmptyState.vue';

const props = defineProps<{
  widget: Widget | null;
  path: string;
  text: string;
  failed: boolean;
}>();

const settings = useEditorSettings();

// The code editor's own theme, so the code reads the same as in the code editor.
useMonacoTheme(settings.theme);

const media = computed(() => {
  const kind = mediaKindOf(props.path);

  return kind === null
    ? null
    : { kind, link: mediaLink(props.text) };
});

const model = shallowRef<monaco.editor.ITextModel | undefined>();

watch(
  () => [props.path, props.text] as const,
  ([path, text]) => {
    model.value?.dispose();

    model.value = path === ''
      ? undefined
      : monaco.editor.createModel(text, monacoLanguageOf(path));
  },
  { immediate: true },
);

const host = useTemplateRef<HTMLElement>('host');
const editor = useMonacoEditor(host, () => model.value, () => undefined);

// Read only: the prototype never changes a widget.
watch(editor, (next: monaco.editor.IStandaloneCodeEditor | undefined) => {
  next?.updateOptions({ readOnly: true, domReadOnly: true });
});

onBeforeUnmount(() => {
  model.value?.dispose();
});
</script>

<template>
  <div class="relative flex min-h-0 flex-1 flex-col" data-ve-code>
    <EmptyState
      v-if="!widget"
      :description="$t('dashboard.visualEditor.code.pick')"
    />
    <p v-else-if="failed" class="p-4 text-sm text-muted-foreground">
      {{ $t('dashboard.visualEditor.code.failed') }}
    </p>
    <MediaFileView
      v-else-if="media"
      class="flex-1"
      :path="path"
      :kind="media.kind"
      :link="media.link"
    />
    <div
      v-show="widget && !failed && !media"
      ref="host"
      class="monaco-component min-h-0 flex-1 overflow-hidden rounded-md"
      :data-ve-code-file="path"
      data-ve-code-host
    />
  </div>
</template>
