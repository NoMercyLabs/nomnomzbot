<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The fire bar of the widget preview (server index.html #fireBar, preview.js refreshFireBar): the events the
// widget listens to, a search that narrows them, Fire and Edit per event. Without the server's samples every
// payload would be empty, so a failed sample fetch is shown and nothing can be fired.
import { computed, ref } from 'vue';
import EditIcon from '~icons/nnz/edit';
import LightningIcon from '~icons/nnz/lightning';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import SearchField from '@/components/layout/SearchField.vue';
import { Button } from '@/components/ui/button';
import { listedEvents, matchingEvents } from './fire-event-list';

const props = defineProps<{
  events: readonly string[];
  failed: boolean;
  // The event whose data tab is open in the editor, marked in the list.
  editing: string | null;
}>();

const emit = defineEmits<{
  fire: [type: string];
  edit: [type: string];
}>();

const search = ref<string>('');
const listed = computed(() => listedEvents(props.events));
const shown = computed(() => matchingEvents(listed.value, search.value));
</script>

<template>
  <section
    class="flex max-h-56 min-h-0 shrink-0 flex-col gap-1"
    :aria-label="$t('codeEditor.labels.previewFireEvent')"
    data-fire-bar
  >
    <h3 class="px-2 text-xs font-medium text-muted-foreground">
      {{ $t('codeEditor.labels.previewFireEvent') }}
    </h3>
    <InlineNotice
      v-if="failed"
      tone="error"
      compact
      class="px-2"
      data-fire-samples-error
    >
      {{ $t('codeEditor.labels.previewFireSamplesError') }}
    </InlineNotice>
    <p v-if="events.length === 0" class="px-2 pb-1 text-sm text-muted-foreground" data-fire-none>
      {{ $t('codeEditor.labels.previewFireNoEvents') }}
    </p>
    <template v-else>
      <SearchField v-model="search" :placeholder="$t('codeEditor.labels.previewFireSearch')" data-fire-search />
      <p v-if="shown.length === 0" class="px-2 pb-1 text-sm text-muted-foreground" data-fire-empty>
        {{ $t('codeEditor.labels.previewFireNoMatch') }}
      </p>
      <ul v-else class="flex min-h-0 flex-col gap-0.5 overflow-y-auto p-0.5">
        <li
          v-for="type in shown"
          :key="type"
          class="flex items-center gap-1 rounded-md"
          :class="{ 'bg-muted': type === editing }"
          :data-type="type"
          :data-editing="type === editing"
          data-fire-row
        >
          <Button
            variant="ghost"
            size="sm"
            class="min-w-0 flex-1 justify-start font-mono text-xs"
            :disabled="failed"
            data-flat
            data-fire-button
            @click="emit('fire', type)"
          >
            <LightningIcon aria-hidden="true" />
            <span class="truncate">{{ type }}</span>
          </Button>
          <Button
            variant="ghost"
            size="sm"
            :disabled="failed"
            :aria-label="$t('codeEditor.labels.previewFireEditSample', { type })"
            data-fire-edit
            @click="emit('edit', type)"
          >
            <EditIcon aria-hidden="true" />
            {{ $t('codeEditor.labels.previewFireEdit') }}
          </Button>
        </li>
      </ul>
    </template>
  </section>
</template>
