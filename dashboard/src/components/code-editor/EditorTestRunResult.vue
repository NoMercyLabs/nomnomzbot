<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What the last test run did (server editor.js showTestRunResult): success or the error, then one ordered timeline
// when the host sent one, else chat output, effects and console apart; the variables the script set in both cases.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import ErrorIcon from '~icons/nnz/alert-circle';
import SuccessIcon from '~icons/nnz/check-circle';
import type { TestRunResult } from '@/composables/useEditorBridge';
import { merge } from '@/lib/array';
import { humanize } from '@/lib/text';
import type { TestRunState } from './useTestRun';

const props = defineProps<{ state: TestRunState }>();

const { t } = useI18n();

type Section = {
  id: string;
  label: string;
  lines: readonly string[];
};

const TIMELINE_TAGS = {
  chat: 'codeEditor.testRun.timelineChat',
  effect: 'codeEditor.testRun.timelineEffect',
  console: 'codeEditor.testRun.timelineConsole',
} as const satisfies Record<string, string>;

function tagOf(kind: string): string {
  const key = Object.entries(TIMELINE_TAGS).find(([known]) => known === kind)?.[1];

  return key
    ? t(key)
    : humanize(kind);
}

function failureOf(result: TestRunResult): string {
  return result.error
    ? t('codeEditor.labels.testRunFailedWith', { error: result.error })
    : t('codeEditor.labels.testRunFailedPlain');
}

// Absent (not empty) when the run kind does not track them, so the panel never claims "none" for them.
function variablesSection(result: TestRunResult): Section[] {
  if (!result.variablesSet)
    return [];

  const lines = Object.entries(result.variablesSet).map(([key, value]) => `${key} = ${value}`);

  return [{
    id: 'variables',
    label: t('codeEditor.labels.variablesSet'),
    lines,
  }];
}

function outputSections(result: TestRunResult): Section[] {
  if (result.timeline.length > 0) {
    const lines = result.timeline.map((row) => `${row.seq}  [${tagOf(row.kind)}]  ${row.text}`);

    return [{
      id: 'timeline',
      label: t('codeEditor.testRun.timeline'),
      lines,
    }];
  }

  const sections: Section[] = [
    {
      id: 'chat',
      label: t('codeEditor.labels.chatOutput'),
      lines: result.chatOutput,
    },
    {
      id: 'effects',
      label: t('codeEditor.labels.capturedEffects'),
      lines: result.effects.map((effect) => `${effect.name}  ${effect.argsPreview}`),
    },
  ];

  return result.console
    ? [...sections, {
        id: 'console',
        label: t('codeEditor.labels.consoleOutput'),
        lines: result.console,
      }]
    : sections;
}

const status = computed(() => {
  if (props.state.kind === 'refused')
    return { ok: false, text: props.state.message || t('codeEditor.labels.testRunFailed') };

  if (props.state.kind !== 'done')
    return undefined;

  const result = props.state.result;

  return result.success
    ? { ok: true, text: t('codeEditor.labels.testRunSuccess', { ms: result.durationMs, calls: result.hostCallCount }) }
    : { ok: false, text: failureOf(result) };
});

const stats = computed(() => {
  if (props.state.kind !== 'done' || props.state.result.success)
    return '';

  const result = props.state.result;

  return t('codeEditor.labels.testRunStats', { ms: result.durationMs, calls: result.hostCallCount });
});

const sections = computed(() => {
  if (props.state.kind !== 'done')
    return [];

  return merge(outputSections(props.state.result), variablesSection(props.state.result));
});
</script>

<template>
  <div v-if="status" class="flex flex-col gap-3" data-test-run-result>
    <div class="flex flex-col gap-0.5">
      <p
        role="status"
        class="flex items-start gap-2 text-sm font-medium"
        :class="status.ok ? 'text-foreground' : 'text-destructive'"
        :data-ok="status.ok"
        data-test-run-status
      >
        <component
          :is="status.ok ? SuccessIcon : ErrorIcon"
          class="mt-0.5 size-4 shrink-0"
          aria-hidden="true"
        />
        <span class="min-w-0 wrap-break-word">{{ status.text }}</span>
      </p>
      <p v-if="stats" class="pl-6 text-xs text-muted-foreground" data-test-run-stats>{{ stats }}</p>
    </div>
    <section
      v-for="section in sections"
      :key="section.id"
      class="flex flex-col gap-1"
      :data-test-run-section="section.id"
    >
      <h3 class="text-xs font-medium text-muted-foreground">{{ section.label }}</h3>
      <p v-if="section.lines.length === 0" class="text-xs text-muted-foreground">
        {{ $t('codeEditor.labels.none') }}
      </p>
      <ol v-else class="flex flex-col gap-0.5 font-mono text-xs text-foreground">
        <li
          v-for="(line, index) in section.lines"
          :key="index"
          class="break-all whitespace-pre-wrap"
          data-test-run-line
        >{{ line }}</li>
      </ol>
    </section>
  </div>
</template>
