<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A command message as one compact line: who, the command as a small chip, its arguments, and under it what
// the run did. It shows "running" until the outcome arrives, then updates in place. Bot replies that answer the
// command sit inside the line. A quiet muted row with a rail, so it never competes with the chat around it.
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChatLine } from '@/api/chat';
import UserName from '@/components/layout/UserName.vue';
import { useTime } from '@/composables/useTime';

import { spacingPadding, type ChatDisplay } from '../chatDisplay';
import { botReplyKinds } from '../commandLines';

const props = defineProps<{
  line: ChatLine;
  display: ChatDisplay;
  compact?: boolean;
  // A viewer sees what their own request did, never the setup behind it (pipeline name, a broken command).
  viewer?: boolean;
}>();

const { t, te } = useI18n();

// A run that reports nothing within this time is shown as finished without a result, not as running forever.
const runningLimitMs = 15_000;

const outcome = computed(() =>
  props.line.command?.outcome ?? null);
const replies = computed<ChatLine[]>(() =>
  props.line.command?.replies ?? []);

const now = useNow({ scheduler: (tick: () => void) => useIntervalFn(tick, 2_000) });
const waitedMs = computed<number>(() => now.value.getTime() - Date.parse(props.line.timestamp));
const running = computed<boolean>(() => outcome.value === null && waitedMs.value < runningLimitMs);

const commandText = computed<string>(() =>
  outcome.value?.commandName ?? props.line.message.split(' ')[0] ?? '');
const argumentsText = computed<string>(() =>
  outcome.value?.arguments ?? props.line.message.split(' ').slice(1).join(' '));

const song = computed(() =>
  outcome.value?.songRequest ?? null);

const refusal = computed<string | null>(() => {
  const code = song.value?.refusalCode;

  if (song.value?.queued !== false)
    return outcome.value?.failure && !props.viewer
      ? t(`dashboard.chat.command.failure.${outcome.value.failure}`)
      : null;

  const key = `dashboard.chat.command.refusal.${code}`;

  return te(key)
    ? t(key)
    : t('dashboard.chat.command.refusal.other');
});

const effects = computed<string[]>(() =>
  (outcome.value?.effects ?? [])
    .filter((effect) => effect !== 'song_request' && !(props.viewer && effect === 'pipeline'))
    .map((effect) =>
      t(`dashboard.chat.command.effect.${effect}`, { name: outcome.value?.pipelineName ?? '' })));

const clock = useTime();
const stamp = computed<string>(() =>
  props.display.timestamps === '12'
    ? clock.time12(props.line.timestamp)
    : clock.time24(props.line.timestamp));
</script>

<template>
  <div
    :data-line-id="line.id"
    data-command-line
    class="flex gap-2 border-s-2 border-border text-sm/6"
    :class="[spacingPadding[display.spacing], compact ? 'px-2' : 'px-3']"
  >
    <time
      v-if="display.timestamps !== 'off'"
      class="flex-none text-muted-foreground tabular-nums"
      :datetime="line.timestamp"
    >{{ stamp }}</time>
    <div class="min-w-0 flex-1 wrap-anywhere">
      <p class="text-muted-foreground">
        <UserName :user-id="line.userId" :name="line.displayName" class="text-foreground" />
        <code data-command-name class="mx-1 rounded-sm bg-muted px-1 font-mono text-xs text-foreground">{{
          commandText
        }}</code>
        <span data-command-arguments>{{ argumentsText }}</span>
      </p>
      <p v-if="running" data-command-running class="text-muted-foreground">
        {{ $t('dashboard.chat.command.running') }}
      </p>
      <p v-else-if="song?.queued" data-command-track class="text-foreground">
        <strong class="font-medium">{{ song.title }}</strong>
        <span class="text-muted-foreground">{{ ' · ' + song.artist }}</span>
        <span v-if="song.position" class="ms-1 text-muted-foreground tabular-nums">{{
          $t('dashboard.chat.command.place', { position: song.position })
        }}</span>
      </p>
      <p v-else-if="refusal" data-command-refusal class="text-destructive/80">
        {{ refusal }}
      </p>
      <p v-else-if="effects.length > 0" data-command-effects class="text-muted-foreground">
        {{ effects.join(' · ') }}
      </p>
      <p
        v-for="reply in replies"
        :key="reply.id"
        data-command-reply
        :data-kind="reply.botReplyKind ?? botReplyKinds.needToKnow"
        :class="reply.botReplyKind === botReplyKinds.fun ? 'text-muted-foreground' : 'text-foreground'"
      >
        {{ reply.message }}
      </p>
    </div>
  </div>
</template>
