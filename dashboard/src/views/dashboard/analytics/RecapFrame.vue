<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One kept recap, drawn by the channel's own recap overlay: the widget's saved build and settings run in the code
// editor's sandboxed preview frame, so a recap the streamer changed looks here as it does on stream.
import { useEventListener } from '@vueuse/core';
import { computed, ref, useTemplateRef, watch } from 'vue';

import type { StreamRecap } from '@/api/streamRecaps';
import { fetchWidgetBuild, type WidgetProject } from '@/api/widgetCode';
import type { Widget } from '@/api/widgets';
import { splitSampleFiles } from '@/components/code-editor/fire/event-sample-files';
import { decodeFrameMessage } from '@/components/code-editor/preview/preview-sdk';
import { PREVIEW_FRAME_SRC, useFrameDocument } from '@/components/code-editor/preview/useFrameDocument';
import { usePreviewFailure } from '@/components/code-editor/preview/usePreviewFailure';
import { useWidgetPreview } from '@/components/code-editor/preview/useWidgetPreview';
import type { JsonObject, JsonValue } from '@/lib/json';

import { captureRecap, withCapturer } from './recapCapture';
import type { RecapSize } from './recapExport';

const props = defineProps<{
  channelId: string;
  widget: Widget;
  project: WidgetProject;
  recap: StreamRecap;
}>();

const RECAP_EVENT = 'raid_recap.show';
// The overlay hides itself after its hold; a saved recap stays up for as long as the dialog is open.
const HOLD_SECONDS = 86_400;

const frame = useTemplateRef<HTMLIFrameElement>('frame');
const { code } = splitSampleFiles(props.project.files);
const ready = ref<boolean>(false);

function ignore(): void {
  // The dialog has no console; the code editor shows what a widget logs.
}

// The picture is a still: nothing rolls, and the widget lays itself out to fill the frame.
const settings = {
  ...props.widget.settings,
  holdSeconds: HOLD_SECONDS,
  roll: false,
  fit: true,
} as JsonObject;

const preview = useWidgetPreview({
  frame,
  entry: props.project.manifest.entry,
  language: props.widget.framework,
  snapshot: () => code,
  libraries: [],
  prebuilt: () => fetchWidgetBuild(props.channelId, props.widget.id),
  widget: () => ({
    id: props.widget.id,
    name: props.widget.name,
    settings,
  }),
  // The preview answers the widget's read of the stream numbers from this sample.
  fireSamples: { [RECAP_EVENT]: props.recap.stats as JsonObject },
  eventSubscriptions: props.widget.eventSubscriptions,
  console: { add: ignore, clear: ignore },
});

const page = computed<string>(() => withCapturer(preview.srcdoc.value));

useFrameDocument(frame, page);

watch(page, () => {
  ready.value = false;
});

// The recap can only be shown once the running widget says it listens for it.
useEventListener(window, 'message', (event: MessageEvent<JsonValue>) => {
  if (ready.value || !frame.value || event.source !== frame.value.contentWindow) return;

  const entry = decodeFrameMessage(event.data);

  if (entry?.kind !== 'subscriptions') return;

  if (!entry.events.includes(RECAP_EVENT) && !entry.events.includes('*')) return;

  ready.value = true;
  preview.fire(RECAP_EVENT, { stream: { id: props.recap.streamId } });
});

const failure = usePreviewFailure(preview);

async function capture(size: RecapSize): Promise<string> {
  const target = frame.value?.contentWindow;

  if (!target)
    throw new Error('The recap is not on the page.');

  return captureRecap(target, size);
}

defineExpose({
  ready,
  failure,
  capture,
});
</script>

<template>
  <!-- scheme-light: a frame whose color scheme differs from the page is painted solid; a widget page is light. -->
  <iframe
    ref="frame"
    class="pointer-events-none block border-0 bg-black scheme-light"
    sandbox="allow-scripts"
    :title="widget.name"
    :src="PREVIEW_FRAME_SRC"
    data-preview-frame
  />
</template>
