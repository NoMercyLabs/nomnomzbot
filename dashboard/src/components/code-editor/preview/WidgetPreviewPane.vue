<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The live preview beside the code, where the server editor puts it (index.html aside.preview): the widget in a
// sandboxed frame, a build or run error over it, and what the widget did under it. The frame has allow-scripts
// only, never allow-same-origin, so the widget runs in an opaque origin with no access to the dashboard.
import { computed, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import RefreshIcon from '~icons/nnz/arrow-refresh-horizontal';
import ErrorIcon from '~icons/nnz/alert-circle';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import type { EditorFiles, EditorWidget } from '@/composables/useEditorBridge';
import type { JsonObject, JsonValue } from '@/lib/json';
import EventFireBar from '../fire/EventFireBar.vue';
import type { EventTabs } from '../fire/useEventTabs';
import type { ConsoleEntry } from '../useEditorConsole';
import type { HostAction } from './host-action';
import PreviewErrorOverlay from './PreviewErrorOverlay.vue';
import PreviewLog from './PreviewLog.vue';
import type { FileLine } from './stack-location';
import { PREVIEW_FRAME_SRC, useFrameDocument } from './useFrameDocument';
import { useWidgetPreview } from './useWidgetPreview';

const props = defineProps<{
  entry: string;
  language: string;
  snapshot: () => EditorFiles;
  log: (entry: ConsoleEntry) => void;
  clearConsole: () => void;
  widget?: EditorWidget;
  fireSamples?: JsonObject;
  eventSubscriptions?: string[];
  previewAction?: HostAction;
  eventTabs: EventTabs;
  // Set when the server could not load the test events: nothing can be fired then.
  fireSamplesError?: string;
  // The event whose data tab was opened last, marked in the fire bar.
  editing: string | null;
}>();

const emit = defineEmits<{
  reveal: [where: FileLine];
  edit: [type: string];
}>();

const pane = useTemplateRef<HTMLElement>('pane');
const frame = useTemplateRef<HTMLIFrameElement>('frame');

const preview = useWidgetPreview({
  frame,
  entry: props.entry,
  language: props.language,
  snapshot: props.snapshot,
  foreground: () =>
    pane.value
      ? getComputedStyle(pane.value).color
      : 'inherit',
  widget: props.widget,
  fireSamples: props.fireSamples,
  eventSubscriptions: props.eventSubscriptions ?? [],
  console: { add: props.log, clear: props.clearConsole },
  previewAction: props.previewAction,
});

const { note, srcdoc, error, log: logRows, events } = preview;

useFrameDocument(frame, srcdoc);
const samplesFailed = computed<boolean>(() => Boolean(props.fireSamplesError));

const { t } = useI18n();

// A failed load names its reason on the next line (server preview.js showNote).
const noteText = computed<string>(() => {
  if (!note.value)
    return '';

  const label = t(`codeEditor.labels.${note.value.key}`, note.value.values);

  return note.value.detail === ''
    ? label
    : `${label}\n${note.value.detail}`;
});

function fire(type: string, data: JsonValue): void {
  preview.fire(type, data);
}

// Without the server's samples every payload would be empty, so nothing is fired at all.
function fireSample(type: string): void {
  if (samplesFailed.value) return;

  preview.fire(type, props.eventTabs.sampleToFire(type));
}

defineExpose({ schedule: preview.schedule, fire });
</script>

<template>
  <aside
    ref="pane"
    class="flex min-h-0 w-full flex-1 flex-col gap-2 rounded-xl border bg-card p-2 text-foreground"
    :aria-label="$t('codeEditor.labels.livePreview')"
    data-widget-preview
  >
    <header class="flex items-center gap-2 px-2 pt-1">
      <h2 class="flex-1 text-xs font-medium text-muted-foreground">
        {{ $t('codeEditor.labels.livePreview') }}
      </h2>
      <Button variant="outline" size="xs" data-preview-refresh @click="preview.rebuildNow">
        <RefreshIcon aria-hidden="true" />
        {{ $t('codeEditor.labels.refresh') }}
      </Button>
    </header>
    <div class="relative min-h-0 flex-1 overflow-hidden rounded-md bg-background" data-preview-body>
      <iframe
        v-show="note === null"
        ref="frame"
        class="size-full border-0 bg-transparent scheme-normal"
        sandbox="allow-scripts"
        :title="$t('codeEditor.labels.widgetPreview')"
        :src="PREVIEW_FRAME_SRC"
        data-preview-frame
      />
      <template v-if="note">
        <p
          v-if="note.error"
          class="absolute inset-0 m-0 flex items-center justify-center gap-2 p-6 text-center text-sm whitespace-pre-line text-destructive"
          role="alert"
          data-preview-note
        >
          <ErrorIcon class="size-4 shrink-0" aria-hidden="true" />
          <span>{{ noteText }}</span>
        </p>
        <div v-else class="absolute inset-0" role="status" data-preview-note>
          <Skeleton class="size-full" />
          <span class="absolute inset-0 flex items-center justify-center p-6 text-sm text-muted-foreground">
            {{ noteText }}
          </span>
        </div>
      </template>
      <PreviewErrorOverlay v-if="error" :error="error" @reveal="(where) => emit('reveal', where)" />
    </div>
    <EventFireBar
      :events="events"
      :failed="samplesFailed"
      :editing="props.editing"
      @fire="fireSample"
      @edit="(type) => emit('edit', type)"
    />
    <PreviewLog :rows="logRows" />
  </aside>
</template>
