<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The selected widget in the code editor's own preview block, for the designer's right panel: its saved source and
// settings, with the stage bar, the fire bar and the log. The source and the samples come from the shared queries,
// so they load once for the canvas, this panel and code mode.
import { useQuery } from '@tanstack/vue-query';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { fetchWidgetBuild } from '@/api/widgetCode';
import { useWidgetSamples, widgetProjectOptions, type Widget } from '@/api/widgets';
import { splitSampleFiles } from '@/components/code-editor/fire/event-sample-files';
import { widgetSampleOf } from '@/components/code-editor/fire/fire-sample';
import { liveStockSamples, useLiveMusic } from '@/components/code-editor/preview/live-music';
import WidgetPreviewPane from '@/components/code-editor/preview/WidgetPreviewPane.vue';
import { Skeleton } from '@/components/ui/skeleton';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import type { JsonObject, JsonValue } from '@/lib/json';
import { overlayWords } from '@/views/dashboard/overlays/words';

void ensureWords(overlayWords);

const props = defineProps<{ widget: Widget }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const liveMusic = useLiveMusic();

const project = useQuery(computed(() => ({
  ...widgetProjectOptions(channelId.value ?? '', props.widget.id),
  enabled: channelId.value !== null,
})));
const samples = useWidgetSamples(channelId, () => props.widget.id);

// The widget's own saved samples (`events/<type>.json`) are no code: they win over the stock sample of their event.
const opened = computed(() => splitSampleFiles(project.data.value?.files ?? {}));
const settings = computed<JsonObject>(() => (props.widget.settings ?? {}) as JsonObject);

const widgetInfo = computed(() => ({
  id: props.widget.id,
  name: props.widget.name,
  settings: settings.value,
}));

// What a fire sends: the saved sample of the event, else the stock one. The same choice the code editor makes.
const sampleSource = {
  sampleToFire: (type: string): JsonValue =>
    widgetSampleOf(
      type,
      liveStockSamples(samples.data.value ?? {}, liveMusic.state.value),
      opened.value.samples,
      settings.value,
    ),
} as const;

// The preview's first frame runs the saved build, as the OBS source does.
function savedBuild(): Promise<string> {
  return fetchWidgetBuild(channelId.value ?? '', props.widget.id);
}

function ignore(): void {
  // The designer has no console; the log under the stage shows what the widget logs.
}

const samplesFailure = computed<string | undefined>(() =>
  samples.isError.value
    ? t('dashboard.overlays.editor.samplesFailed')
    : undefined);
</script>

<template>
  <div class="h-80" data-ve-preview-panel>
    <!-- The pane reads its source once, so it starts when the source and the samples are both answered. -->
    <WidgetPreviewPane
      v-if="project.data.value && (samples.data.value || samples.isError.value)"
      :key="widget.id"
      :entry="project.data.value.manifest.entry"
      :language="widget.framework"
      :snapshot="() => opened.code"
      :log="ignore"
      :clear-console="ignore"
      :widget="widgetInfo"
      :fire-samples="samples.data.value"
      :fire-samples-error="samplesFailure"
      :event-subscriptions="widget.eventSubscriptions"
      :prebuilt="widget.activeVersionId ? savedBuild : undefined"
      :edited="() => false"
      :event-tabs="sampleSource"
      :editing="null"
    />
    <Skeleton v-else class="size-full" />
  </div>
</template>
