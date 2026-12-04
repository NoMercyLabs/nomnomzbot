<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A failed build or a widget error, over the preview (server preview.js showError). The message is one button:
// a click anywhere on it moves the editor to the line. The stack folds open under Details.
import { ref, watch } from 'vue';
import ErrorIcon from '~icons/nnz/alert-circle';
import ChevronIcon from '~icons/nnz/chevron-down';
import { Button } from '@/components/ui/button';
import type { PreviewError } from './preview-error';
import type { FileLine } from './stack-location';

const props = defineProps<{ error: PreviewError }>();

const emit = defineEmits<{ reveal: [where: FileLine] }>();

const TITLES = {
  build: 'codeEditor.labels.previewErrorBuildTitle',
  run: 'codeEditor.labels.previewErrorRunTitle',
} as const satisfies Record<PreviewError['kind'], string>;

const open = ref<boolean>(false);

watch(() => props.error, () => {
  open.value = false;
});

function reveal(): void {
  if (props.error.where) {
    emit('reveal', props.error.where);
  }
}
</script>

<template>
  <div
    class="absolute inset-x-2 top-2 z-10 flex max-h-[calc(100%-1rem)] flex-col gap-1 overflow-auto rounded-[calc(var(--radius-md)-8px)] border border-destructive bg-popover p-1 text-popover-foreground shadow-md"
    role="alert"
    data-preview-error
    :data-kind="error.kind"
  >
    <div class="flex items-start gap-1">
      <button
        type="button"
        class="flex min-w-0 flex-1 flex-col items-start gap-1 rounded-[calc(var(--radius-md)-12px)] p-2 text-left text-sm outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
        data-preview-error-main
        @click="reveal"
      >
        <strong class="flex items-center gap-1.5 font-semibold text-destructive">
          <ErrorIcon class="size-4 shrink-0" aria-hidden="true" />
          {{ $t(TITLES[error.kind]) }}
        </strong>
        <span class="wrap-anywhere whitespace-pre-wrap" data-preview-error-message>{{ error.message }}</span>
        <code v-if="error.where" class="font-mono text-xs text-muted-foreground" data-preview-error-where>
          {{ $t('codeEditor.labels.previewErrorLine', { file: error.where.file, line: error.where.line }) }}
        </code>
      </button>
      <Button
        v-if="error.details"
        variant="ghost"
        size="xs"
        class="mt-1"
        :aria-expanded="open"
        data-preview-error-toggle
        @click="open = !open"
      >
        {{ $t('codeEditor.labels.previewErrorDetails') }}
        <ChevronIcon data-icon="inline-end" aria-hidden="true" />
      </Button>
    </div>
    <pre
      v-if="open"
      class="m-0 overflow-auto rounded-[calc(var(--radius-md)-12px)] bg-muted p-2 font-mono text-xs text-muted-foreground"
      data-preview-error-stack
    >{{ error.details }}</pre>
  </div>
</template>
