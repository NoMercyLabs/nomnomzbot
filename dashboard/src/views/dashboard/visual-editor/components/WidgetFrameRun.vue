<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One widget on the canvas, run by the code editor's own preview: the widget's saved source and settings in the
// sandboxed preview frame. The live overlay address cannot be framed (X-Frame-Options: deny).
// The preview builds once; it only builds again when asked, so a failed frame never retries by itself.
import { computed, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import type { WidgetProject } from '@/api/widgetCode';
import type { Widget } from '@/api/widgets';
import type { EditorLibrary } from '@/components/code-editor/library-files';
import { PREVIEW_FRAME_SRC, useFrameDocument } from '@/components/code-editor/preview/useFrameDocument';
import { useWidgetPreview } from '@/components/code-editor/preview/useWidgetPreview';
import type { JsonObject } from '@/lib/json';

const props = defineProps<{
  widget: Widget;
  project: WidgetProject;
  libraries: readonly EditorLibrary[];
}>();

const emit = defineEmits<{
  failed: [reason: string];
}>();

const { t } = useI18n();
const frame = useTemplateRef<HTMLIFrameElement>('frame');

function ignore(): void {
  // The canvas has no console; the code editor shows what a widget logs.
}

const preview = useWidgetPreview({
  frame,
  entry: props.project.manifest.entry,
  language: props.widget.framework,
  snapshot: () => props.project.files,
  libraries: props.libraries,
  widget: () => ({
    id: props.widget.id,
    name: props.widget.name,
    settings: (props.widget.settings ?? {}) as JsonObject,
  }),
  eventSubscriptions: props.widget.eventSubscriptions,
  console: { add: ignore, clear: ignore },
});

useFrameDocument(frame, preview.srcdoc);

const failure = computed<string | null>(() => {
  const note = preview.note.value;

  if (note?.error)
    return [t(`codeEditor.labels.${note.key}`, note.values), note.detail].filter(Boolean).join(' ');

  return preview.error.value?.message ?? null;
});

watch(failure, (reason: string | null) => {
  if (reason !== null) {
    emit('failed', reason);
  }
});
</script>

<template>
  <!-- scheme-light: a frame whose color scheme differs from the page is painted solid; a widget page is light. -->
  <iframe
    ref="frame"
    class="pointer-events-none block size-full border-0 bg-transparent scheme-light"
    sandbox="allow-scripts"
    :title="widget.name"
    :src="PREVIEW_FRAME_SRC"
    data-ve-frame
  />
</template>
