<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A command message as one compact line: who, the command as a small chip, its arguments and what the run did
// (Stoney 2026-12-24: "it can be placed in one line"). It shows "running" until the outcome arrives, then updates
// in place. A queued song's card and the bot replies that answer the command sit under it.
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import ChatBot from '~icons/nnz/chat-bot';
import Smile from '~icons/nnz/smile';

import type { ChatLine } from '@/api/chat';
import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import UserName from '@/components/layout/UserName.vue';
import { useProviderName } from '@/composables/useProviderName';

import { shownNameColor, type ChatDisplay } from '../chatDisplay';
import { isWebAddress, linkHost, type ShownPreview } from '../chatLinks';
import { botReplyKinds } from '../commandLines';
import { lineMutedText, type LineTone } from '../lineTone';
import ChatLineFrame from './ChatLineFrame.vue';
import LinkPreviewCard from './LinkPreviewCard.vue';

const props = defineProps<{
  line: ChatLine;
  display: ChatDisplay;
  compact?: boolean;
  // A viewer sees what their own request did, never the setup behind it (pipeline name, a broken command).
  viewer?: boolean;
}>();

const { t, te } = useI18n();
const providerName = useProviderName();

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

// A queued song is named under the line, so the link or the words that asked for it say nothing more.
const argumentsText = computed<string>(() =>
  song.value?.queued
    ? ''
    : outcome.value?.arguments ?? props.line.message.split(' ').slice(1).join(' '));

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

// The cover stands at the left edge of the line, under the time, or in the picture's place of a two-row line
// (Stoney 2026-12-24: "make the cover part of the left side"). A line without a left column keeps it in the card.
const cover = computed<string | undefined>(() => {
  const edge = props.compact
    ? 'absolute left-2'
    : 'absolute left-3';

  if (props.display.rows === 'two')
    return props.display.avatars
      ? `${edge} size-9 -mt-6.5`
      : undefined;

  return props.display.timestamps === 'off'
    ? undefined
    : `${edge} size-10`;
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

const nameColor = computed<string | undefined>(() =>
  shownNameColor(props.line.color, props.display.nameColors));

// Where the queued song stands. An older run has no place, and says only that the song is in the queue.
const place = computed<string>(() => {
  const position = song.value?.position;

  return position
    ? t('dashboard.chat.command.place', { position })
    : t('dashboard.chat.command.queued');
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
    <template #head="{ stamp }">
      <p data-command-head class="wrap-anywhere">
        <!-- Real spaces, so the line also reads and copies as separate words. -->
        <UserName :user-id="line.userId" :name="line.displayName" :style="{ color: nameColor }" />{{ ' ' }}
        <time
          v-if="stamp"
          class="text-xs tabular-nums"
          :class="lineMutedText"
          :datetime="line.timestamp"
        >{{ stamp }}</time>{{ ' ' }}
        <code data-command-name class="rounded-sm bg-muted px-1 font-mono text-xs">{{
          commandText
        }}</code>{{ ' ' }}
        <span v-if="argumentsText" data-command-arguments>{{ argumentsText }}</span>{{ ' ' }}
        <span v-if="running" data-command-running class="text-muted-foreground">{{
          $t('dashboard.chat.command.running')
        }}</span>
        <span v-else-if="refusal" data-command-refusal class="font-medium">{{ refusal }}</span>
        <span v-else-if="effects.length > 0" data-command-effects class="text-muted-foreground">{{
          effects.join(' · ')
        }}</span>
      </p>
    </template>
    <div v-if="song?.queued && songCard" data-command-track class="mt-1">
      <LinkPreviewCard :shown="songCard" :images="display.previewImages" :cover="cover">
        <template #note>
          <span class="truncate">{{ song.artist }}</span>
          <span class="flex-none whitespace-pre tabular-nums">{{ ' · ' + place }}</span>
        </template>
        <template v-if="song.provider" #mark>
          <PlatformLogo data-song-brand :platform="song.provider" class="ml-1 size-6 flex-none self-center" />
          <span class="sr-only">{{ providerName(song.provider) }}</span>
        </template>
      </LinkPreviewCard>
    </div>
    <p v-else-if="song?.queued" data-command-track>
      <strong class="font-medium">{{ song.title }}</strong>
      <span class="text-muted-foreground tabular-nums">{{ ' · ' + song.artist + ' · ' + place }}</span>
      <template v-if="song.provider">
        <PlatformLogo data-song-brand :platform="song.provider" class="ml-2 inline size-6" />
        <span class="sr-only">{{ providerName(song.provider) }}</span>
      </template>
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
