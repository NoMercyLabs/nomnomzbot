<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Test button of one event type, on a list row and in the editor header. One press opens a preview of the
// sample event; nothing goes out. Send live asks first, naming what reaches the stream, and only the accepted
// confirm fires the sample for real. Only people who can edit responses see it.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import Play from '~icons/nnz/play';

import { useTestEventResponse } from '@/api/eventResponses';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import IconAction from '@/components/layout/IconAction.vue';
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
import { errorText } from '@/lib/errors';

import EventResponseTestResult from './EventResponseTestResult.vue';
import { useEventName } from './useEventName';

// compact: an icon, for a list row where the words do not fit beside the switch.
const props = defineProps<{ eventType: string; compact?: boolean }>();

const { t } = useI18n();
const { can } = useCan();
const eventName = useEventName();
const { channelId } = useCurrentChannel();
const test = useTestEventResponse(channelId);
// A second mutation for the live send: a failed send leaves the preview of the first one on screen.
const sendTest = useTestEventResponse(channelId);

const open = ref(false);
const askingLive = ref(false);
const shown = computed(() => sendTest.data.value ?? test.data.value);
const preview = computed(() => sendTest.data.value === undefined);
const busy = computed(() => test.isPending.value || sendTest.isPending.value);
const liveEffects = computed(() => [
  t('dashboard.eventResponses.test.live.chat'),
  t('dashboard.eventResponses.test.live.speech'),
  t('dashboard.eventResponses.test.live.overlay'),
  t('dashboard.eventResponses.test.live.pipeline'),
]);

function run(): void {
  open.value = true;
  sendTest.reset();
  test.mutate({ eventType: props.eventType, live: false });
}

function sendLive(): void {
  sendTest.mutate(
    { eventType: props.eventType, live: true },
    {
      onSettled: () => {
        askingLive.value = false;
      },
    },
  );
}
</script>

<template>
  <template v-if="can('eventresponses:write')">
    <IconAction
      v-if="compact"
      data-event-test
      :label="$t('dashboard.eventResponses.test.button')"
      :loading="test.isPending.value"
      @click="run"
    >
      <Play class="size-5" aria-hidden="true" />
    </IconAction>
    <Button
      v-else
      data-event-test
      type="button"
      variant="outline"
      size="sm"
      :loading="test.isPending.value"
      @click="run"
    >
      {{ $t('dashboard.eventResponses.test.button') }}
    </Button>
    <Dialog v-model:open="open">
      <DialogContent
        data-event-test-dialog
        :show-close-button="false"
        class="flex max-h-[90vh] min-h-0 flex-col gap-0 overflow-hidden p-0 sm:max-w-lg"
      >
        <DialogHeader class="flex-none px-6 pt-6 pb-4">
          <DialogTitle class="text-lg font-semibold">
            {{ $t('dashboard.eventResponses.test.title', { event: eventName(eventType) }) }}
          </DialogTitle>
          <DialogDescription class="text-sm text-muted-foreground">
            {{ $t('dashboard.eventResponses.test.description') }}
          </DialogDescription>
        </DialogHeader>
        <div class="min-h-0 flex-1 overflow-y-auto px-6 pb-4">
          <p v-if="test.isPending.value" role="status" class="flex items-center gap-2 text-sm text-muted-foreground">
            <Spinner />
            {{ $t('dashboard.eventResponses.test.running') }}
          </p>
          <InlineNotice v-else-if="test.isError.value" tone="error" compact>
            {{ $t('dashboard.eventResponses.test.error') }} {{ errorText(test.error.value, t) }}
          </InlineNotice>
          <template v-else-if="shown">
            <InlineNotice v-if="sendTest.isError.value" data-test-live-error tone="error" compact>
              {{ $t('dashboard.eventResponses.test.error') }} {{ errorText(sendTest.error.value, t) }}
            </InlineNotice>
            <EventResponseTestResult :result="shown" :preview="preview" />
          </template>
        </div>
        <DialogFooter class="flex-none border-t border-border px-6 py-4">
          <DialogClose as-child>
            <Button type="button" variant="outline">{{ $t('dashboard.eventResponses.test.close') }}</Button>
          </DialogClose>
          <Button
            data-event-test-live
            type="button"
            :loading="sendTest.isPending.value"
            @click="askingLive = true"
          >
            {{ $t('dashboard.eventResponses.test.live.button') }}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
    <ConfirmDialog
      v-model:open="askingLive"
      :title="$t('dashboard.eventResponses.test.live.title', { event: eventName(eventType) })"
      :description="$t('dashboard.eventResponses.test.live.description')"
      :consequences="liveEffects"
      :action="$t('dashboard.eventResponses.test.live.button')"
      :pending="busy"
      @confirm="sendLive"
    />
  </template>
</template>
