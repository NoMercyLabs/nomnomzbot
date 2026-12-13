<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Loads one widget's saved source for the canvas and runs it in WidgetFrameRun. A load or build that fails shows
// the widget's name and the reason in its box; nothing loads again by itself.
import { useQuery } from '@tanstack/vue-query';
import { computed, ref } from 'vue';
import ErrorIcon from '~icons/nnz/alert-circle';

import { fetchScriptLibraries, type ScriptLibrary } from '@/api/codeScripts';
import { fetchWidgetProject, fetchWidgetSamples, type WidgetProject } from '@/api/widgetCode';
import type { Widget } from '@/api/widgets';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { JsonObject } from '@/lib/json';

import WidgetFrameRun from './WidgetFrameRun.vue';

const props = defineProps<{ widget: Widget }>();

const { channelId } = useCurrentChannel();

// The same query the Code view reads, so the source loads once.
const project = useQuery({
  queryKey: computed(() => ['channels', channelId.value, 'widgets', props.widget.id, 'project']),
  queryFn: (): Promise<WidgetProject> =>
    fetchWidgetProject(channelId.value as string, props.widget.id),
  enabled: computed<boolean>(() => channelId.value !== null),
  staleTime: Infinity,
  retry: false,
});

// Only a Vue widget has the build step that an `@lib/<slug>` import needs.
const isVue = computed<boolean>(() => props.widget.framework.toLowerCase() === 'vue');
const libraries = useQuery({
  queryKey: ['code-scripts', 'libraries'],
  queryFn: async (): Promise<ScriptLibrary[]> => (await fetchScriptLibraries()) ?? [],
  enabled: isVue,
  staleTime: Infinity,
  retry: false,
});

// A Vue widget waits for the libraries; a failed library read still builds, and an `@lib` import then names it.
const librariesSettled = computed<boolean>(() =>
  !isVue.value || libraries.data.value !== undefined || libraries.isError.value,
);

// The bot's stock event samples, read once for every widget on the canvas (a read: nothing is sent anywhere).
// A failed read still runs the widget; it then shows its settings-driven look without events.
const samples = useQuery({
  queryKey: computed(() => ['channels', channelId.value, 'widgets', 'samples']),
  queryFn: (): Promise<JsonObject> => fetchWidgetSamples(channelId.value as string),
  enabled: computed<boolean>(() => channelId.value !== null),
  staleTime: Infinity,
  retry: false,
});
const samplesSettled = computed<boolean>(() =>
  samples.data.value !== undefined || samples.isError.value,
);

const ready = computed<boolean>(() =>
  project.data.value !== undefined && librariesSettled.value && samplesSettled.value,
);

const runFailure = ref<string | null>(null);

const failure = computed<string | null>(() =>
  project.isError.value
    ? project.error.value?.message ?? ''
    : runFailure.value,
);
</script>

<template>
  <div class="relative size-full" data-ve-widget-frame>
    <WidgetFrameRun
      v-if="ready && project.data.value"
      :widget="widget"
      :project="project.data.value"
      :libraries="libraries.data.value ?? []"
      :samples="samples.data.value ?? {}"
      @failed="(reason) => (runFailure = reason)"
    />
    <div
      v-if="failure !== null"
      class="absolute inset-0 flex flex-col items-center justify-center gap-2 border border-dashed border-destructive bg-background/80 p-4 text-center text-3xl"
      role="alert"
      data-ve-frame-failed
    >
      <span class="flex items-center gap-3 font-medium text-foreground">
        <ErrorIcon class="size-8 shrink-0 text-destructive" aria-hidden="true" />
        {{ widget.name }}
      </span>
      <span class="line-clamp-3 text-2xl text-muted-foreground">
        {{ failure || $t('dashboard.visualEditor.frameFailed') }}
      </span>
    </div>
    <div
      v-else-if="!ready"
      class="absolute inset-0 flex items-center justify-center border border-dashed text-3xl text-muted-foreground"
      role="status"
      data-ve-frame-loading
    >
      {{ widget.name }}
    </div>
  </div>
</template>
