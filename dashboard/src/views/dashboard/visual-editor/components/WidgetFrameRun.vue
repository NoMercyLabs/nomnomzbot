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
// sandboxed preview frame, fed the code editor's event samples in a loop. The live overlay address cannot be framed
// (X-Frame-Options: deny).
// The preview builds once; it only builds again when asked, so a failed frame never retries by itself.
import { useEventListener } from '@vueuse/core';
import { computed, onBeforeUnmount, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { fetchWidgetBuild, type WidgetProject } from '@/api/widgetCode';
import type { Widget } from '@/api/widgets';
import { splitSampleFiles } from '@/components/code-editor/fire/event-sample-files';
import { widgetSampleOf } from '@/components/code-editor/fire/fire-sample';
import { liveStockSamples, useLiveMusic } from '@/components/code-editor/preview/live-music';
import { PREVIEW_FRAME_SRC, useFrameDocument } from '@/components/code-editor/preview/useFrameDocument';
import { useWidgetPreview } from '@/components/code-editor/preview/useWidgetPreview';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { JsonObject, JsonValue } from '@/lib/json';

import { paintReportOf, usePaintAreas, withPaintReporter } from './paintAreas';
import { usePreviewFires } from './previewFires';
import { useSampleLoops } from './sampleLoops';
import { useSampleLoop } from './useSampleLoop';

const props = defineProps<{
  widget: Widget;
  project: WidgetProject;
  // The bot's stock event samples, as the code editor's fire bar has them.
  samples: JsonObject;
}>();

const emit = defineEmits<{
  failed: [reason: string];
}>();

const { t } = useI18n();
const frame = useTemplateRef<HTMLIFrameElement>('frame');

function ignore(): void {
  // The canvas has no console; the code editor shows what a widget logs.
}

// The widget's own saved samples (`events/<type>.json`) are no code: they win over the stock sample of their event.
const opened = splitSampleFiles(props.project.files);
const settings = (props.widget.settings ?? {}) as JsonObject;
// The channel's real song: Now Playing shows it, and the music samples carry it.
const liveMusic = useLiveMusic();

const { channelId } = useCurrentChannel();

const preview = useWidgetPreview({
  frame,
  entry: props.project.manifest.entry,
  language: props.widget.framework,
  snapshot: () => opened.code,
  libraries: [],
  // The canvas shows saved widgets: it runs the bot's own build, as the OBS source does.
  prebuilt: () => fetchWidgetBuild(channelId.value as string, props.widget.id),
  widget: () => ({
    id: props.widget.id,
    name: props.widget.name,
    settings,
  }),
  fireSamples: props.samples,
  live: () => liveMusic.music.value,
  eventSubscriptions: props.widget.eventSubscriptions,
  console: { add: ignore, clear: ignore },
});

// The frame also says where the widget draws, so a click on a full-screen widget's drawn part picks it.
const page = computed<string>(() => withPaintReporter(preview.srcdoc.value));

useFrameDocument(frame, page);

const paintAreas = usePaintAreas();

useEventListener(window, 'message', (event: MessageEvent<JsonValue>) => {
  if (event.source !== frame.value?.contentWindow) return;

  const report = paintReportOf(event.data);

  if (report !== undefined) {
    paintAreas.set(props.widget.id, report);
  }
});

onBeforeUnmount(() => paintAreas.remove(props.widget.id));

function sampleOf(type: string): JsonValue {
  const stock = liveStockSamples(props.samples, liveMusic.state.value);

  return widgetSampleOf(type, stock, opened.samples, settings);
}

// Loop off by default: the widget shows its idle look until a Test click, or until its loop switch turns on.
const loops = useSampleLoops();
const looping = computed<boolean>(() => loops.isOn(props.widget.id));

useSampleLoop(preview, sampleOf, looping);

// The inspector's Test buttons fire into this frame only.
function fireOnce(type: string): void {
  preview.fire(type, sampleOf(type));
}

const unregister = usePreviewFires().register(props.widget.id, fireOnce);

onBeforeUnmount(unregister);

const failure = computed<string | null>(() => {
  const note = preview.note.value;

  if (note?.error)
    return [t(`codeEditor.labels.${note.key}`, note.values), note.detail].filter(Boolean).join(' ');

  // A run error (a sample that asks the bot for speech, which the preview has not) leaves the widget on screen;
  // the code editor shows it. Only a widget that does not build fails its box.
  const error = preview.error.value;

  return error?.kind === 'build'
    ? error.message
    : null;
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
    :data-ve-looping="looping"
    data-ve-frame
  />
</template>
