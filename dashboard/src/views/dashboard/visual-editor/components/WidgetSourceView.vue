<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useQuery } from '@tanstack/vue-query';
import * as monaco from 'monaco-editor/editor/editor.api.js';
import { computed, onBeforeUnmount, shallowRef, useTemplateRef, watch } from 'vue';

import { fetchWidgetProject, type WidgetProject } from '@/api/widgetCode';
import type { Widget } from '@/api/widgets';
import { monacoLanguageOf } from '@/components/code-editor/editor-languages';
import { useEditorSettings } from '@/components/code-editor/useEditorViewOptions';
import { useMonacoEditor } from '@/components/code-editor/useMonacoEditor';
import { useMonacoTheme } from '@/components/code-editor/useMonacoTheme';
import EmptyState from '@/components/layout/EmptyState.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const props = defineProps<{ widget: Widget | null }>();

const { channelId } = useCurrentChannel();
const settings = useEditorSettings();

// The code editor's own theme, so the code reads the same as in the code editor.
useMonacoTheme(settings.theme);

const project = useQuery({
  queryKey: computed(() => ['channels', channelId.value, 'widgets', props.widget?.id ?? null, 'project']),
  queryFn: (): Promise<WidgetProject> =>
    fetchWidgetProject(channelId.value as string, props.widget?.id as string),
  enabled: computed<boolean>(() => channelId.value !== null && props.widget !== null),
  retry: false,
});

const model = shallowRef<monaco.editor.ITextModel | undefined>();

watch(
  () => project.data.value,
  (next: WidgetProject | undefined) => {
    model.value?.dispose();

    model.value = next
      ? monaco.editor.createModel(next.files[next.manifest.entry] ?? '', monacoLanguageOf(next.manifest.entry))
      : undefined;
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
    <p v-else-if="project.isError.value" class="p-4 text-sm text-muted-foreground">
      {{ $t('dashboard.visualEditor.code.failed') }}
    </p>
    <div
      v-show="widget && !project.isError.value"
      ref="host"
      class="monaco-component min-h-0 flex-1 overflow-hidden rounded-md"
      data-ve-code-host
    />
  </div>
</template>
