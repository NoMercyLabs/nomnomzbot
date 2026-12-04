<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The problems the language service found in every file, under the code. A row opens its place.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import ErrorIcon from '~icons/nnz/alert-circle';
import InfoIcon from '~icons/nnz/info-circle';
import WarningIcon from '~icons/nnz/alert-triangle';
import type { Problem, ProblemSeverity } from './useWorkspaceProblems';

const props = defineProps<{ problems: readonly Problem[] }>();

const emit = defineEmits<{ reveal: [problem: Problem] }>();

const { t } = useI18n();

const ICONS = {
  error: {
    icon: ErrorIcon,
    tone: 'text-destructive',
    label: 'codeEditor.labels.severityError',
  },
  warning: {
    icon: WarningIcon,
    tone: 'text-warning',
    label: 'codeEditor.labels.severityWarning',
  },
  info: {
    icon: InfoIcon,
    tone: 'text-muted-foreground',
    label: 'codeEditor.labels.severityInfo',
  },
} as const satisfies Record<ProblemSeverity, {
  icon: object;
  tone: string;
  label: string;
}>;

// path:line:column, the form an editor and a terminal both link.
function placeOf(problem: Problem): string {
  return `${problem.path}:${problem.line}:${problem.column}`;
}

function countOf(severity: ProblemSeverity): number {
  return props.problems.filter((problem) => problem.severity === severity).length;
}

function countText(count: number, one: string, many: string): string {
  return t(count === 1
    ? one
    : many, { count });
}

const summary = computed(() => {
  if (props.problems.length === 0)
    return t('codeEditor.labels.noProblems');

  return t('codeEditor.labels.problemSummary', {
    errors: countText(countOf('error'), 'codeEditor.labels.errorsOne', 'codeEditor.labels.errorsMany'),
    warnings: countText(countOf('warning'), 'codeEditor.labels.warningsOne', 'codeEditor.labels.warningsMany'),
  });
});
</script>

<template>
  <section class="flex min-h-0 flex-col gap-1" :aria-label="$t('codeEditor.labels.problems')">
    <header class="flex items-baseline gap-2 px-2 pt-1">
      <h2 class="text-xs font-medium text-muted-foreground">
        {{ $t('codeEditor.labels.problems') }}
      </h2>
      <span class="text-xs text-muted-foreground" data-problem-summary>{{ summary }}</span>
    </header>
    <p v-if="problems.length === 0" class="px-2 pb-1 text-sm text-muted-foreground">
      {{ $t('codeEditor.labels.noProblemsDetected') }}
    </p>
    <ul v-else class="flex min-h-0 flex-col gap-0.5 overflow-y-auto">
      <li v-for="problem in problems" :key="`${problem.path}:${problem.line}:${problem.column}:${problem.code}`">
        <button
          type="button"
          data-editor-problem
          class="flex w-full items-start gap-2 rounded-md px-2 py-1.5 text-left text-sm outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
          @click="emit('reveal', problem)"
        >
          <component
            :is="ICONS[problem.severity].icon"
            class="mt-0.5 size-4 shrink-0"
            :class="ICONS[problem.severity].tone"
            :aria-label="$t(ICONS[problem.severity].label)"
            role="img"
          />
          <span class="min-w-0 flex-1 text-foreground">{{ problem.message }}</span>
          <span class="shrink-0 font-mono text-xs text-muted-foreground" data-problem-where>
            {{ placeOf(problem) }}
          </span>
        </button>
      </li>
    </ul>
  </section>
</template>
