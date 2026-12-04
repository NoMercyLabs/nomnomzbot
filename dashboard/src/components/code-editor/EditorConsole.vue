<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The console beside the problems: one row per console call, with its time, level, text and source line
// (server preview.js addConsoleRow). The level shows as an icon and a word, never as color alone.
import { nextTick, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import ErrorIcon from '~icons/nnz/alert-circle';
import WarningIcon from '~icons/nnz/alert-triangle';
import DebugIcon from '~icons/nnz/bug';
import LogIcon from '~icons/nnz/chevron-right';
import ClearIcon from '~icons/nnz/eraser';
import InfoIcon from '~icons/nnz/info-circle';
import { Button } from '@/components/ui/button';
import { formatTime } from '@/lib/time';
import type { ConsoleLevel, ConsoleRow } from './useEditorConsole';

const props = defineProps<{ rows: readonly ConsoleRow[] }>();

const emit = defineEmits<{ clear: [] }>();

const { locale } = useI18n();

const LEVELS = {
  log: {
    icon: LogIcon,
    tone: 'text-muted-foreground',
    label: 'codeEditor.labels.consoleLevelLog',
  },
  info: {
    icon: InfoIcon,
    tone: 'text-muted-foreground',
    label: 'codeEditor.labels.consoleLevelInfo',
  },
  warn: {
    icon: WarningIcon,
    // The light theme's warning token reaches 2.7:1 on a card, under the 4.5:1 a word needs: full foreground.
    tone: 'text-foreground',
    label: 'codeEditor.labels.consoleLevelWarn',
  },
  error: {
    icon: ErrorIcon,
    tone: 'text-destructive',
    label: 'codeEditor.labels.consoleLevelError',
  },
  debug: {
    icon: DebugIcon,
    tone: 'text-muted-foreground',
    label: 'codeEditor.labels.consoleLevelDebug',
  },
} as const satisfies Record<ConsoleLevel, {
  icon: object;
  tone: string;
  label: string;
}>;

function timeOf(row: ConsoleRow): string {
  return formatTime(row.at, 'timeSeconds', locale.value);
}

const list = useTemplateRef<HTMLElement>('list');

// The newest row stays in view, the way a terminal follows its output.
watch(() => props.rows, async () => {
  await nextTick();
  list.value?.scrollTo({ top: list.value.scrollHeight });
});
</script>

<template>
  <section class="flex min-h-0 flex-col gap-1" :aria-label="$t('codeEditor.labels.consoleTitle')" data-editor-console>
    <header class="flex items-center gap-2 px-2 pt-1">
      <h2 class="flex-1 text-xs font-medium text-muted-foreground">
        {{ $t('codeEditor.labels.consoleTitle') }}
      </h2>
      <Button variant="outline" size="xs" data-console-clear @click="emit('clear')">
        <ClearIcon aria-hidden="true" />
        {{ $t('codeEditor.labels.consoleClear') }}
      </Button>
    </header>
    <p v-if="rows.length === 0" class="px-2 pb-1 text-sm text-muted-foreground" data-console-empty>
      {{ $t('codeEditor.labels.consoleEmpty') }}
    </p>
    <ol
      v-else
      ref="list"
      class="flex min-h-0 flex-col overflow-y-auto p-0.5 font-mono text-xs"
      aria-live="polite"
      :aria-label="$t('codeEditor.labels.consoleTitle')"
    >
      <li
        v-for="row in rows"
        :key="row.id"
        class="flex items-start gap-2 rounded-md px-1.5 py-1"
        data-console-row
        :data-level="row.level"
        :data-text="row.text"
      >
        <time class="shrink-0 text-muted-foreground" data-console-time>{{ timeOf(row) }}</time>
        <span class="flex w-14 shrink-0 items-center gap-1" :class="LEVELS[row.level].tone">
          <component :is="LEVELS[row.level].icon" class="size-3.5 shrink-0" aria-hidden="true" />
          <span data-console-level>{{ $t(LEVELS[row.level].label) }}</span>
        </span>
        <span class="min-w-0 flex-1 wrap-break-word whitespace-pre-wrap text-foreground" data-console-text>{{ row.text }}</span>
        <span class="shrink-0 text-muted-foreground" data-console-source>{{ row.where }}</span>
      </li>
    </ol>
  </section>
</template>
