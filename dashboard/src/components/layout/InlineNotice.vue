<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one inline notice: page or mutation feedback that sits in the flow (a plan gate, a closed queue,
// a failed run, a stored draft). A failure of a whole panel stays in PanelCard state="error".
// tone picks the border and text from the existing tokens; no tone is filled with the accent.
// compact is the plain one-line form with no border (error compact = the old destructive line).
// The action slot holds the one primary action of the notice; siblings stay outline.
// Attributes (data-* hooks, class) fall through to the root element.
import { computed, type Component } from 'vue';
import AlertCircle from '~icons/nnz/alert-circle';
import AlertTriangle from '~icons/nnz/alert-triangle';

import ErrorId from '@/components/layout/ErrorId.vue';
import { Button } from '@/components/ui/button';
import { explainedRefusal, reasonText } from '@/lib/errors';

type NoticeTone = 'info' | 'warning' | 'error' | 'success' | 'gated';

const TONE_BOX = {
  info: 'border bg-muted',
  warning: 'border border-warning/50 bg-muted',
  error: 'border border-destructive/50 text-destructive',
  success: 'border border-success/50 bg-muted',
  gated: 'border bg-muted/50 text-muted-foreground',
} as const satisfies Record<NoticeTone, string>;

const TONE_LINE = {
  info: 'text-muted-foreground',
  warning: 'text-foreground',
  error: 'text-destructive',
  success: 'text-foreground',
  gated: 'text-muted-foreground',
} as const satisfies Record<NoticeTone, string>;

// Only the tones that report a problem lead with an icon, so color is never the only cue.
const TONE_ICON = {
  error: AlertCircle,
  warning: AlertTriangle,
} as const satisfies Partial<Record<NoticeTone, Component>>;

// onRetry is a prop, not an emit, so the Try again button shows only for a caller that listens.
const props = withDefaults(
  defineProps<{
    tone: NoticeTone;
    title?: string;
    compact?: boolean;
    role?: 'alert' | 'status';
    // The failed call the words are about: the cause and what to do show on a line under them. The error ID joins
    // only when the server gave no reason: a refusal the person can solve needs no support.
    error?: Error | null;
    onRetry?: () => void;
  }>(),
  {
    title: undefined,
    compact: false,
    role: undefined,
    error: undefined,
    onRetry: undefined,
  },
);

const icon = computed<Component | undefined>(() =>
  props.tone === 'error' || props.tone === 'warning'
    ? TONE_ICON[props.tone]
    : undefined);

const resolvedRole = computed(() => props.role ?? (props.tone === 'error'
  ? 'alert'
  : 'status'));

const rootClass = computed(() =>
  props.compact
    ? `m-0 flex flex-wrap items-center gap-x-3 gap-y-1 text-sm ${TONE_LINE[props.tone]}`
    : `m-0 flex flex-wrap items-center justify-between gap-3 rounded-lg px-4 py-3 text-sm ${TONE_BOX[props.tone]}`);
</script>

<template>
  <div :role="resolvedRole" :data-tone="tone" :class="rootClass">
    <div class="flex min-w-0 flex-[1_1_14rem] items-start gap-2">
      <component :is="icon"
                 v-if="icon"
                 data-notice-icon
                 class="mt-0.5 size-4 flex-none"
                 aria-hidden="true"
      />
      <div class="min-w-0 flex-1 text-balance">
        <p v-if="title" data-notice-title class="m-0 font-medium">
          {{ title }}
        </p>
        <slot />
        <span v-if="error" data-notice-reason class="block">{{ reasonText(error, $t) }}</span>
        <ErrorId v-if="error && !explainedRefusal(error)" :error="error" />
      </div>
    </div>
    <span
      v-if="$slots.action || onRetry"
      data-notice-action
      class="flex shrink-0 items-center gap-2"
    >
      <slot name="action" />
      <Button v-if="onRetry"
              data-notice-retry
              type="button"
              variant="outline"
              size="sm"
              @click="onRetry"
      >
        {{ $t('common.flow.retry') }}
      </Button>
    </span>
  </div>
</template>
