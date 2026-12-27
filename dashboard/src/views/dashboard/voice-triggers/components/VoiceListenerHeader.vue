<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The voice listener in the page header: whether it is open, when it last reported a match, and a
// button that opens it in its own small Chrome window. The link carries the listener token, so it is opened, never shown.
import ArrowUpRight from '~icons/nnz/arrow-up-right';
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { VoiceTrigger } from '@/api/voiceTriggers';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { agoText } from '@/lib/time';

// Undefined means not known yet: still loading, or the answer failed.
const props = defineProps<{
  triggers: VoiceTrigger[] | undefined;
  open: boolean | undefined;
  link: string | undefined;
}>();

const { t, locale } = useI18n();

// The clock ticks, so "just now" ages on a page that stays open.
const now = useNow({ scheduler: (tick: () => void) => useIntervalFn(tick, 1000) });

const latest = computed<string | undefined>(() =>
  (props.triggers ?? [])
    .map((item): string | null | undefined => item.lastFiredAt)
    .filter((at): at is string => typeof at === 'string')
    .sort()
    .at(-1));

const stateLabel = computed<string>(() => {
  if (props.open === undefined)
    return t('dashboard.voiceTriggers.listener.unknown');

  return props.open
    ? t('dashboard.voiceTriggers.listener.open')
    : t('dashboard.voiceTriggers.listener.closed');
});

const lastMatch = computed<string>(() => {
  if (latest.value === undefined)
    return t('dashboard.voiceTriggers.listener.none');

  if (now.value.getTime() - new Date(latest.value).getTime() < 60_000)
    return t('dashboard.voiceTriggers.listener.justNow');

  return t('dashboard.voiceTriggers.listener.last', {
    ago: agoText(latest.value, now.value, locale.value),
  });
});

function popOut(): void {
  if (props.link) {
    window.open(props.link, 'nnz-voice-listener', 'popup,width=520,height=560');
  }
}
</script>

<template>
  <div data-voice-listener-header class="flex flex-wrap items-center gap-2">
    <StatusBadge
      data-voice-listener-status
      :tone="open === true ? 'ok' : 'off'"
      :label="stateLabel"
    />
    <span
      v-if="triggers !== undefined"
      data-voice-listener-last
      class="text-sm text-muted-foreground"
    >
      {{ lastMatch }}
    </span>
    <Button
      data-voice-listener-popout
      type="button"
      variant="outline"
      size="sm"
      :disabled-reason="link ? undefined : t('common.off.waitForData')"
      @click="popOut"
    >
      <ArrowUpRight class="size-4" aria-hidden="true" />
      {{ t('dashboard.voiceTriggers.listener.popout') }}
    </Button>
  </div>
</template>
