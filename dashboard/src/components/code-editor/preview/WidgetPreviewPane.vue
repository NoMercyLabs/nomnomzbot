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
import ErrorIcon from '~icons/nnz/alert-circle';
import { useChannelVolume } from '@/api/audioMix';
import { Skeleton } from '@/components/ui/skeleton';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { EditorFiles, EditorWidget } from '@/composables/useEditorBridge';
import type { JsonObject, JsonValue } from '@/lib/json';
import EventFireBar from '../fire/EventFireBar.vue';
import type { EventTabs } from '../fire/useEventTabs';
import type { EditorLibrary } from '../library-files';
import type { ConsoleEntry } from '../useEditorConsole';
import type { HostAction } from './host-action';
import PreviewErrorOverlay from './PreviewErrorOverlay.vue';
import PreviewLog from './PreviewLog.vue';
import PreviewStageBar from './PreviewStageBar.vue';
import type { FileLine } from './stack-location';
import { PREVIEW_FRAME_SRC, useFrameDocument } from './useFrameDocument';
import { usePreviewStage } from './usePreviewStage';
import { useLiveMusic } from './live-music';
import { useWidgetPreview } from './useWidgetPreview';

const props = defineProps<{
  entry: string;
  language: string;
  snapshot: () => EditorFiles;
  libraries?: readonly EditorLibrary[];
  log: (entry: ConsoleEntry) => void;
  clearConsole: () => void;
  widget?: EditorWidget;
  fireSamples?: JsonObject;
  eventSubscriptions?: string[];
  previewAction?: HostAction;
  // The widget's saved build: the first frame runs it, so the compiler loads only on the first edit.
  prebuilt?: () => Promise<string>;
  // Says the code has edits that are not saved, so the saved build is not what the author sees.
  edited?: () => boolean;
  // Only the sample a fire sends, so a page without the code editor (the visual editor's designer) needs no Monaco.
  eventTabs: Pick<EventTabs, 'sampleToFire'>;
  // Set when the server could not load the test events: nothing can be fired then.
  fireSamplesError?: string;
  // The event whose data tab was opened last, marked in the fire bar.
  editing: string | null;
}>();

const emit = defineEmits<{
  reveal: [where: FileLine];
  edit: [type: string];
}>();

const frame = useTemplateRef<HTMLIFrameElement>('frame');
const body = useTemplateRef<HTMLElement>('body');

const {
  choice,
  custom,
  backdrop,
  fits,
  zoomIn,
  zoomOut,
  toggleFit,
  scale,
  stageStyle,
  frameStyle,
} = usePreviewStage(body, props.widget?.size);

const liveMusic = useLiveMusic();
const { channelId } = useCurrentChannel();
const channelVolume = useChannelVolume(channelId);

const preview = useWidgetPreview({
  frame,
  entry: props.entry,
  language: props.language,
  snapshot: props.snapshot,
  libraries: props.libraries ?? [],
  widget: () => props.widget,
  fireSamples: props.fireSamples,
  live: () => liveMusic.music.value,
  channelVolume: () => channelVolume.value,
  eventSubscriptions: props.eventSubscriptions ?? [],
  console: { add: props.log, clear: props.clearConsole },
  previewAction: props.previewAction,
  prebuilt: props.prebuilt,
  edited: props.edited,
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

// The Preview tool window's header holds the Refresh button.
defineExpose({
  schedule: preview.schedule,
  applySettings: preview.applySettings,
  fire,
  refresh: preview.refresh,
});
</script>

<template>
  <div
    class="flex size-full min-h-0 flex-col gap-2 text-foreground"
    data-widget-preview
  >
    <PreviewStageBar
      v-model:size="choice"
      v-model:custom="custom"
      v-model:backdrop="backdrop"
      :fits="fits"
      :scale="scale"
      @zoom-in="zoomIn"
      @zoom-out="zoomOut"
      @toggle-fit="toggleFit"
    />
    <div class="relative min-h-0 flex-1 overflow-hidden rounded-md bg-background">
      <div
        ref="body"
        class="flex size-full"
        :class="fits ? 'overflow-hidden' : 'overflow-auto'"
        data-preview-body
      >
        <div
          v-show="note === null"
          class="preview-stage m-auto shrink-0 overflow-hidden"
          :style="stageStyle"
          :data-backdrop="backdrop"
          data-preview-stage
        >
          <!-- scheme-light: the browser paints a frame solid when its color scheme differs from the page inside
               it, and a widget page is light. -->
          <iframe
            ref="frame"
            class="block max-w-none origin-top-left border-0 bg-transparent scheme-light"
            :style="frameStyle"
            sandbox="allow-scripts"
            :title="$t('codeEditor.labels.widgetPreview')"
            :src="PREVIEW_FRAME_SRC"
            data-preview-frame
          />
        </div>
      </div>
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
  </div>
</template>

<style scoped>
/* These stand in for the stream behind the widget, not for dashboard surfaces, so they are the same in both
   themes. The checkerboard is mid gray: black and white text both read on it. */
.preview-stage[data-backdrop='checker'] {
  background: repeating-conic-gradient(#8c8c8c 0% 25%, #7a7a7a 0% 50%) 0 0 / 16px 16px;
}

.preview-stage[data-backdrop='dark'] {
  background: #0e0e10;
}

.preview-stage[data-backdrop='light'] {
  background: #fff;
}

.preview-stage[data-backdrop='game'] {
  background:
    radial-gradient(circle at 78% 20%, #fff3b0 0 6%, transparent 7%),
    radial-gradient(ellipse at 20% 105%, #14532d 0 38%, transparent 39%),
    radial-gradient(ellipse at 75% 110%, #3f6212 0 45%, transparent 46%),
    linear-gradient(#2563eb, #7dd3fc 55%, #fb923c 72%, #78350f);
}
</style>
