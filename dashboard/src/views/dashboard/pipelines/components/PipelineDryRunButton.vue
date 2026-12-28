<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Test run button of a buildable that runs a pipeline (a command or a timer). One press dry-runs the saved
// pipeline with sample values and opens a dialog with what it would say and what each step did. Nothing is sent.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useTestRunPipeline } from '@/api/pipelines';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { Spinner } from '@/components/ui/spinner';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { ensureWords } from '@/i18n';
import { errorText } from '@/lib/errors';

import { pipelineWords } from './stepWords';

void ensureWords(pipelineWords);

const props = defineProps<{ pipelineId: string; name: string }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const test = useTestRunPipeline(channelId);

const open = ref(false);

function run(): void {
  open.value = true;

  test.mutate({
    id: props.pipelineId,
    variables: {},
    mode: 'dry',
  });
}
</script>

<template>
  <template v-if="can('pipelines:write')">
    <Button
      data-pipeline-dry-run
      type="button"
      variant="outline"
      size="sm"
      :loading="test.isPending.value"
      @click="run"
    >
      {{ $t('dashboard.pipelines.dryRun.button') }}
    </Button>
    <Dialog v-model:open="open">
      <DialogContent
        data-pipeline-dry-run-dialog
        :show-close-button="false"
        class="flex max-h-[90vh] min-h-0 flex-col gap-0 overflow-hidden p-0 sm:max-w-lg"
      >
        <DialogHeader class="flex-none px-6 pt-6 pb-4">
          <DialogTitle class="text-lg font-semibold">
            {{ $t('dashboard.pipelines.dryRun.title', { name }) }}
          </DialogTitle>
          <DialogDescription class="text-sm text-muted-foreground">
            {{ $t('dashboard.pipelines.dryRun.description') }}
          </DialogDescription>
        </DialogHeader>
        <div class="min-h-0 flex-1 overflow-y-auto px-6 pb-4">
          <p v-if="test.isPending.value" role="status" class="flex items-center gap-2 text-sm text-muted-foreground">
            <Spinner />
            {{ $t('dashboard.pipelines.dryRun.running') }}
          </p>
          <InlineNotice v-else-if="test.isError.value" tone="error" compact>
            {{ $t('dashboard.pipelines.dryRun.error') }} {{ errorText(test.error.value, t) }}
          </InlineNotice>
          <div v-else-if="test.data.value" class="grid gap-4" data-pipeline-dry-run-result>
            <InlineNotice :tone="test.data.value.success ? 'info' : 'error'" compact>
              {{
                test.data.value.success
                  ? $t('dashboard.pipelines.dryRun.passed', { ms: test.data.value.durationMs })
                  : `${$t('dashboard.pipelines.dryRun.failed')} ${test.data.value.error ?? ''}`
              }}
            </InlineNotice>
            <section v-if="test.data.value.chatOutput.length > 0" class="grid gap-1">
              <h3 class="text-sm font-medium">{{ $t('dashboard.pipelines.dryRun.chat') }}</h3>
              <p
                v-for="(line, index) in test.data.value.chatOutput"
                :key="index"
                class="rounded-md bg-muted px-3 py-2 text-sm"
              >
                {{ line }}
              </p>
            </section>
            <section class="grid gap-1">
              <h3 class="text-sm font-medium">{{ $t('dashboard.pipelines.dryRun.steps') }}</h3>
              <p v-if="(test.data.value.trace ?? []).length === 0" class="text-sm text-muted-foreground">
                {{ $t('dashboard.pipelines.dryRun.noSteps') }}
              </p>
              <ol v-else class="grid gap-1 text-sm">
                <li v-for="step in test.data.value.trace" :key="step.stepId" data-dry-run-step>
                  <span class="font-medium">{{ step.stepType }}</span>
                  <span v-if="step.output || step.error" class="text-muted-foreground">
                    {{ step.error ?? step.output }}
                  </span>
                </li>
              </ol>
            </section>
          </div>
        </div>
        <DialogFooter class="flex-none border-t border-border px-6 py-4">
          <DialogClose as-child>
            <Button type="button" variant="outline">{{ $t('dashboard.pipelines.dryRun.close') }}</Button>
          </DialogClose>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  </template>
</template>
