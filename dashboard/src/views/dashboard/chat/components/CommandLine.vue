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
import ChatBot from '~icons/nnz/chat-bot';
import Smile from '~icons/nnz/smile';
import Terminal from '~icons/nnz/terminal';

import type { ChatLine } from '@/api/chat';
import UserName from '@/components/layout/UserName.vue';
import { splitLinks } from '@/lib/text';

import type { ChatDisplay } from '../chatDisplay';
import { isWebAddress, linkHost, type ShownPreview } from '../chatLinks';
import { botReplyKinds } from '../commandLines';
import type { LineTone } from '../lineTone';
import ChatLineFrame from './ChatLineFrame.vue';
import LinkPreviewCard from './LinkPreviewCard.vue';
import MessageWords from './MessageWords.vue';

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

// The word as typed, prefix included. A command that matched on other words is shown by its name.
const commandText = computed<string>(() => {
  const typed = props.line.message.split(' ')[0] ?? '';
  const name = outcome.value?.commandName ?? typed;

  return typed.toLowerCase().endsWith(name.toLowerCase())
    ? typed
    : name;
});

const song = computed(() =>
  outcome.value?.songRequest ?? null);

// A queued song is named under the line, so the link that asked for it says nothing more. Other words stay.
const argumentsText = computed<string>(() => {
  const typed = outcome.value?.arguments ?? props.line.message.split(' ').slice(1).join(' ');

  if (!song.value?.queued)
    return typed;

  return splitLinks(typed)
    .filter((part) => part.kind === 'text')
    .map((part) => part.value)
    .join('')
    .trim();
});

// The queued track as a link card, or null when link cards are off or an older run has no address.
const songCard = computed<ShownPreview | null>(() => {
  const url = song.value?.url;

  if (!song.value || !url || !props.display.linkPreviews || !isWebAddress(url))
    return null;

  return {
    href: url,
    preview: {
      host: linkHost(url),
      title: song.value.title,
      description: song.value.artist,
      imageUrl: song.value.imageUrl,
    },
  };
});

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

// A refused or failed command is the one thing on this line worth a warm tint.
const tone = computed<LineTone>(() =>
  refusal.value === null
    ? 'neutral'
    : 'warning');

// The header says what the run did. A song request says it either way; any other outcome is named by the
// first of these effects it has; without one there is no header row.
const titledEffects = ['sound', 'overlay'] as const;

const title = computed<string | null>(() => {
  if (song.value)
    return song.value.queued
      ? 'songQueued'
      : 'songRefused';

  return titledEffects.find((effect) => outcome.value?.effects.includes(effect)) ?? null;
});

// A song outcome already says what the bot's text reply says, so the reply is not drawn twice.
const shownReplies = computed<ChatLine[]>(() =>
  song.value
    ? []
    : replies.value);

const kindOf = (reply: ChatLine) =>
  reply.botReplyKind ?? botReplyKinds.needToKnow;

const isFun = (reply: ChatLine): boolean =>
  reply.botReplyKind === botReplyKinds.fun;
</script>

<template>
  <ChatLineFrame
    :data-line-id="line.id"
    data-command-line
    :display="display"
    :timestamp="line.timestamp"
    :tone="tone"
    :compact="compact"
  >
    <template #icon>
      <Terminal class="size-4" />
    </template>
    <template v-if="title" #label>
      {{ $t(`dashboard.chat.command.title.${title}`) }}
    </template>
    <p class="wrap-anywhere">
      <!-- Real spaces, so the line also reads and copies as separate words. -->
      <UserName :user-id="line.userId" :name="line.displayName" />{{ ' ' }}
      <code data-command-name class="rounded-sm bg-muted px-1 font-mono text-xs">{{
        commandText
      }}</code>{{ ' ' }}
      <span data-command-arguments><MessageWords :text="argumentsText" /></span>
    </p>
    <p v-if="running" data-command-running class="text-muted-foreground">
      {{ $t('dashboard.chat.command.running') }}
    </p>
    <div v-else-if="song?.queued && songCard" data-command-track class="mt-1">
      <LinkPreviewCard :shown="songCard" :images="display.previewImages">
        <template #note>
          <span class="truncate">{{ song.artist }}</span>
          <span v-if="song.position" class="flex-none whitespace-pre tabular-nums">{{
            ' · ' + $t('dashboard.chat.command.place', { position: song.position })
          }}</span>
        </template>
      </LinkPreviewCard>
    </div>
    <p v-else-if="song?.queued" data-command-track>
      <strong class="font-medium">{{ song.title }}</strong>
      <span class="text-muted-foreground">{{ ' · ' + song.artist }}</span>
      <span v-if="song.position" class="text-muted-foreground tabular-nums">{{
        ' · ' + $t('dashboard.chat.command.place', { position: song.position })
      }}</span>
    </p>
    <p v-else-if="refusal" data-command-refusal class="font-medium">
      {{ refusal }}
    </p>
    <p v-else-if="effects.length > 0" data-command-effects class="text-muted-foreground">
      {{ effects.join(' · ') }}
    </p>
    <p
      v-for="reply in shownReplies"
      :key="reply.id"
      data-command-reply
      :data-kind="kindOf(reply)"
      class="mt-0.5 flex items-start gap-1.5 wrap-anywhere"
      :class="isFun(reply) ? 'text-xs/5 text-muted-foreground' : 'font-medium'"
    >
      <component :is="isFun(reply) ? Smile : ChatBot" class="mt-0.5 size-4 flex-none" aria-hidden="true" />
      <span class="sr-only">{{ $t(`dashboard.chat.command.replyKind.${kindOf(reply)}`) }}</span>
      <span class="min-w-0 text-pretty">{{ reply.message }}</span>
    </p>
  </ChatLineFrame>
</template>
