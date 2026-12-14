<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->

<!-- One overlay widget in the code editor: its files, live preview, fire bar, history and settings form. The
     overlay page and the visual editor both open a widget's code through this one part. -->
<script setup lang="ts">
import { computed, shallowRef, type VNode, watch } from 'vue';

import type { Widget } from '@/api/widgets';
import CodeEditor from '@/components/code-editor/CodeEditorWindow.vue';
import { useCan } from '@/composables/useCan';
import type { JsonObject } from '@/lib/json';

import OverlaySettings from './OverlaySettings.vue';
import type { OverlayEditorSession, OverlayEditor } from './useOverlayEditor';

const props = defineProps<{
  widget: Widget;
  editor: OverlayEditor;
  session: OverlayEditorSession;
}>();

const emit = defineEmits<{ close: [] }>();

// `actions` are the host page's controls in the editor bar; `close` leaves like Close, asking about unsaved code.
defineSlots<{
  actions?: (props: { close: () => void }) => VNode[];
}>();

const { can } = useCan();

// What the settings form in the editor holds, so it is still there after another tool window was open.
const editorSettings = shallowRef<JsonObject>();

watch(() => props.session, () => {
  editorSettings.value = undefined;
});

// The editor's preview reads the widget's saved settings; the API types them as a free-form object.
const editorWidget = computed(() => {
  const source = props.widget.obsSetup;

  return {
    id: props.widget.id,
    name: props.widget.name,
    settings: (props.widget.settings ?? {}) as JsonObject,
    size: source
      ? { width: Number(source.width), height: Number(source.height) }
      : undefined,
  };
});

function showSettings(
  values: JsonObject,
  edited: boolean,
  preview: (values: JsonObject, edited: boolean) => void,
): void {
  editorSettings.value = values;
  preview(values, edited);
}
</script>

<template>
  <CodeEditor
    :title="widget.name"
    :draft-key="`widget.${widget.id}`"
    :files="session.project.files"
    :entry="session.project.manifest.entry"
    :language="widget.framework"
    :sdk-types="session.sdkTypes ?? ''"
    :sdk-types-unavailable="session.sdkTypes === null"
    :libraries="session.libraries"
    :widget="editorWidget"
    :fire-samples="session.samples"
    :fire-samples-error="session.samplesError"
    :event-subscriptions="widget.eventSubscriptions"
    :initial-history="session.versions"
    :history="editor.history"
    :save="editor.save"
    :preview-action="editor.previewAction"
    :prebuilt="widget.activeVersionId ? editor.savedBuild : undefined"
    :upload-media="can('sounds:write') ? editor.uploadMedia : undefined"
    @close="emit('close')"
  >
    <template #actions="{ close }">
      <slot name="actions" :close="close" />
    </template>
    <template #settings="{ preview, typed }">
      <OverlaySettings
        :widget="widget"
        :typed="typed && { ...session.project, files: typed }"
        :unsaved="editorSettings"
        embedded
        @change="(values, edited) => showSettings(values, edited, preview)"
      />
    </template>
  </CodeEditor>
</template>
