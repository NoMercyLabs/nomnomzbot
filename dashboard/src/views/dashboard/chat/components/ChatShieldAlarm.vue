<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The loudest state in the chat (Stoney 2026-12-22: "turn the chat red loud and proud ... the highest visibility
// priority"). It slides in once and holds still; it has no close control and no setting hides it.
// Screen readers hear the state once through the alert; the ticking time sits outside it.
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import ShieldCheck from '~icons/nnz/shield-check';

import { Button } from '@/components/ui/button';
import { formatTime } from '@/lib/time';

import type { AlarmKind } from '../useChatAlarm';

const props = defineProps<{
  kind: AlarmKind;
  since: string | null;
  by: string | null;
  canTurnOff: boolean;
  turningOff: boolean;
}>();

defineEmits<{ turnOff: [] }>();

const { t, locale } = useI18n();
const now = useNow({ scheduler: (tick: () => void) =>
  useIntervalFn(tick, 30_000) });

const detail = computed(() => {
  if (props.since === null)
    return '';

  const time = formatTime(props.since, 'relative', locale.value, now.value);

  return props.by === null
    ? t('dashboard.chat.alarm.started', { time })
    : t('dashboard.chat.alarm.startedBy', { time, name: props.by });
});
</script>

<template>
  <div
    data-chat-alarm
    :data-kind="kind"
    class="@container flex min-h-11 flex-none items-center gap-2 bg-destructive py-1 pr-1 pl-3 text-sm text-destructive-foreground motion-safe:animate-in motion-safe:fade-in motion-safe:slide-in-from-top-1 motion-safe:duration-200"
  >
    <ShieldCheck class="size-5 flex-none" aria-hidden="true" />
    <p class="flex min-w-0 flex-1 items-baseline gap-2">
      <span role="alert" class="sr-only">{{ $t(`dashboard.chat.alarm.title.${kind}`) }}</span>
      <span aria-hidden="true" class="min-w-0 truncate font-bold @md:hidden">
        {{ $t(`dashboard.chat.alarm.short.${kind}`) }}
      </span>
      <span aria-hidden="true" class="hidden min-w-0 truncate font-bold @md:inline">
        {{ $t(`dashboard.chat.alarm.title.${kind}`) }}
      </span>
      <span v-if="detail" data-alarm-detail class="hidden min-w-0 truncate @md:inline">{{ detail }}</span>
    </p>
    <Button
      v-if="canTurnOff"
      data-alarm-turn-off
      variant="outline"
      size="sm"
      class="flex-none"
      :disabled="turningOff"
      @click="$emit('turnOff')"
    >
      {{ $t('dashboard.chat.alarm.turnOff') }}
    </Button>
  </div>
</template>
