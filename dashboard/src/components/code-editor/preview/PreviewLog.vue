<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the widget did that would reach the bot: fired events, actions, claims, data reads and errors, one row
// each (server preview.js addLogEntry). An error row carries an icon, so color is never the only cue.
import { nextTick, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import ErrorIcon from '~icons/nnz/alert-circle';
import { logText, type LogEntry, type LogRow } from './preview-log';

const props = defineProps<{ rows: readonly LogRow[] }>();

const { t } = useI18n();

const TONES = {
  fired: 'text-muted-foreground',
  action: 'text-foreground',
  claim: 'text-foreground',
  data: 'text-muted-foreground',
  error: 'text-destructive',
} as const satisfies Record<LogEntry['kind'], string>;

function textOf(entry: LogEntry): string {
  const text = logText(entry);

  if ('raw' in text)
    return text.raw;

  return t(`codeEditor.labels.${text.key}`, text.values);
}

const list = useTemplateRef<HTMLElement>('list');

// The newest row stays in view.
watch(() => props.rows, async () => {
  await nextTick();
  list.value?.scrollTo({ top: list.value.scrollHeight });
});
</script>

<template>
  <section v-if="rows.length > 0" class="flex max-h-40 min-h-0 shrink-0 flex-col gap-1" data-preview-log>
    <h3 class="px-2 text-xs font-medium text-muted-foreground">
      {{ $t('codeEditor.labels.whatWidgetDid') }}
    </h3>
    <ol
      ref="list"
      class="flex min-h-0 flex-col overflow-y-auto p-0.5 font-mono text-xs"
      aria-live="polite"
      :aria-label="$t('codeEditor.labels.whatWidgetDid')"
    >
      <li
        v-for="row in rows"
        :key="row.id"
        class="flex items-start gap-1.5 rounded-md px-1.5 py-1 wrap-break-word whitespace-pre-wrap"
        :class="TONES[row.entry.kind]"
        data-preview-log-row
        :data-kind="row.entry.kind"
      >
        <ErrorIcon v-if="row.entry.kind === 'error'" class="mt-px size-3.5 shrink-0" aria-hidden="true" />
        <span class="min-w-0 flex-1">{{ textOf(row.entry) }}</span>
      </li>
    </ol>
  </section>
</template>
