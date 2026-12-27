<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Test one script: pick the event to test with (or none) and run it. A test run is a dry run:
// nothing it does reaches chat. The sample events are the bot's one shared list. The bot does not yet say
// which events a script handles, so the choice keeps the events that hand over a value the script's own
// code reads; a script that reads nothing from its trigger is tested with no event.
import { useQuery, type UseQueryReturnType } from '@tanstack/vue-query';
import { computed, ref } from 'vue';
import Play from '~icons/nnz/play';

import { fetchTestTriggers } from '@/api/codeScripts';
import { readInputs } from '@/components/code-editor/script-inputs';
import TestEventPicker from '@/components/code-editor/TestEventPicker.vue';
import { useTestEventName } from '@/components/code-editor/useTestEventName';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Skeleton } from '@/components/ui/skeleton';
import type { TestTrigger } from '@/composables/useEditorBridge';
import { useCan } from '@/composables/useCan';

import { eventsFor } from './scriptInputs';
import ScriptTestTimeline from './ScriptTestTimeline.vue';
import type { SessionRun } from './sessionRun';
import { useScriptTester } from './useScriptTester';

const props = defineProps<{
  scriptId: string;
  scriptName: string;
  source: string;
}>();
const emit = defineEmits<{ ran: [run: Omit<SessionRun, 'id'>] }>();

const { can } = useCan();
const tester = useScriptTester(() => props.scriptId);
const triggers: UseQueryReturnType<TestTrigger[], Error> = useQuery({
  queryKey: ['code-scripts', 'test-triggers'],
  queryFn: fetchTestTriggers,
});

const ownEvents = computed<TestTrigger[]>(() =>
  eventsFor(triggers.data.value ?? [], readInputs(props.source).variables),
);
const picked = ref<string | null>(null);
const chosen = computed<TestTrigger | null>(
  () => ownEvents.value.find((sample) => sample.id === picked.value) ?? null,
);

// The timeline already lists every chat message; the plain chat lines show only when it does not.
const unlistedChat = computed<string[]>(() => {
  const last = tester.last.value;

  if (last === null || last.timeline.some((step) => step.kind === 'chat'))
    return [];

  return last.chatOutput;
});

const eventName = useTestEventName();

async function run(): Promise<void> {
  const event = chosen.value;
  const result = await tester.run(event);

  if (!result) return;

  emit('ran', {
    scriptId: props.scriptId,
    scriptName: props.scriptName,
    at: new Date(),
    trigger: event && eventName(event),
    result,
  });
}
</script>

<template>
  <PanelCard
    data-slot="script-test"
    class="shrink-0"
    pad
    :title="$t('dashboard.scripts.test.title')"
    :description="$t('dashboard.scripts.test.note')"
  >
    <div class="grid gap-4 text-sm">
      <section
        v-if="can('code:script:author')"
        data-slot="script-test-trigger"
        class="grid gap-3 border-b pb-4"
      >
        <h3 class="font-medium">{{ $t('dashboard.scripts.test.trigger') }}</h3>
        <div class="flex flex-wrap items-end gap-x-3 gap-y-2">
          <Skeleton v-if="triggers.isPending.value"
                    class="h-9 min-w-0 flex-1"
                    data-test-events-loading
          />
          <Field v-else-if="ownEvents.length > 0" class="min-w-0 flex-1">
            <FieldLabel for="script-test-event">{{ $t('dashboard.scripts.test.event') }}</FieldLabel>
            <TestEventPicker id="script-test-event" v-model="picked" :triggers="ownEvents" />
          </Field>
          <Button
            variant="outline"
            :disabled="tester.limited.value || triggers.isPending.value"
            :loading="tester.running.value"
            @click="run"
          >
            <Play aria-hidden="true" />
            {{ $t('dashboard.scripts.test.run') }}
          </Button>
        </div>
        <InlineNotice v-if="triggers.isError.value"
                      tone="error"
                      :error="triggers.error.value"
                      compact
                      data-test-events-error
                      :on-retry="() => void triggers.refetch()"
        >
          {{ $t('dashboard.scripts.test.eventsError') }}
        </InlineNotice>
      </section>
      <span v-if="tester.limited.value" role="status" class="text-muted-foreground">
        {{ $t('dashboard.scripts.test.limited') }}
      </span>

      <div
        v-if="tester.last.value"
        data-slot="script-test-result"
        class="grid gap-3"
      >
        <StatusBadge
          :tone="tester.last.value.success ? 'ok' : 'bad'"
          :label="
            $t(
              tester.last.value.success
                ? 'dashboard.scripts.test.worked'
                : 'dashboard.scripts.test.failed',
              { ms: tester.last.value.durationMs },
            )
          "
          class="w-fit font-medium"
        />
        <p v-if="tester.last.value.error" class="text-muted-foreground wrap-break-word">
          {{ tester.last.value.error }}
        </p>
        <section
          v-if="tester.last.value.timeline.length > 0"
          data-slot="script-test-timeline-section"
          class="grid gap-3 border-t pt-4"
        >
          <h3 class="font-medium">{{ $t('dashboard.scripts.test.timeline') }}</h3>
          <ScriptTestTimeline :steps="tester.last.value.timeline" />
        </section>
        <p
          v-for="(line, index) in unlistedChat"
          :key="index"
          class="text-muted-foreground"
        >
          {{ line }}
        </p>
      </div>
      <InlineNotice v-if="tester.failure.value" tone="error" compact>
        {{ tester.failure.value }}
      </InlineNotice>
    </div>
  </PanelCard>
</template>
