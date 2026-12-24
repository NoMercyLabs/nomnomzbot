<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What a command brought, under its message: the queued song, or the bot replies that answer it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import ChatBot from '~icons/nnz/chat-bot';
import Smile from '~icons/nnz/smile';

import type { ChatLine } from '@/api/chat';
import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import { useProviderName } from '@/composables/useProviderName';

import type { ChatDisplay } from '../chatDisplay';
import { isWebAddress, linkHost, type ShownPreview } from '../chatLinks';
import { botReplyKinds } from '../commandLines';
import LinkPreviewCard from './LinkPreviewCard.vue';

const props = defineProps<{
  line: ChatLine;
  display: ChatDisplay;
  compact?: boolean;
}>();

const { t } = useI18n();
const providerName = useProviderName();

const song = computed(() =>
  props.line.command?.outcome?.songRequest ?? null);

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

// The cover stands at the left edge of the line, under the time or under the person's picture (Stoney
// 2026-12-24: "make the cover part of the left side"). A line without a left column keeps it in the card.
const cover = computed<string | undefined>(() => {
  const { avatars, rows, timestamps } = props.display;
  const leftColumn = rows === 'two'
    ? avatars
    : timestamps !== 'off';

  if (!leftColumn)
    return undefined;

  const edge = props.compact
    ? 'left-2'
    : 'left-3';
  const size = rows === 'two'
    ? 'size-9'
    : 'size-10';

  return `absolute ${edge} ${size}`;
});

// Where the queued song stands. An older run has no place, and says only that the song is in the queue.
const place = computed<string>(() => {
  const position = song.value?.position;

  return position
    ? t('dashboard.chat.command.place', { position })
    : t('dashboard.chat.command.queued');
});

// A song outcome already says what the bot's text reply says, so the reply is not drawn twice.
const replies = computed<ChatLine[]>(() =>
  song.value
    ? []
    : props.line.command?.replies ?? []);

const kindOf = (reply: ChatLine) =>
  reply.botReplyKind ?? botReplyKinds.needToKnow;

const isFun = (reply: ChatLine): boolean =>
  reply.botReplyKind === botReplyKinds.fun;
</script>

<template>
  <div v-if="song?.title && songCard" data-command-track class="mt-1">
    <LinkPreviewCard :shown="songCard" :images="display.previewImages" :cover="cover">
      <template #note>
        <span class="truncate">{{ song.artist }}</span>
        <span v-if="song.queued" class="flex-none whitespace-pre tabular-nums">{{ ' · ' + place }}</span>
      </template>
      <template v-if="song.provider" #mark>
        <PlatformLogo data-song-brand :platform="song.provider" class="ml-1 size-6 flex-none self-center" />
        <span class="sr-only">{{ providerName(song.provider) }}</span>
      </template>
    </LinkPreviewCard>
  </div>
  <p v-else-if="song?.title" data-command-track>
    <strong class="font-medium">{{ song.title }}</strong>
    <span v-if="song.artist" class="text-muted-foreground">{{ ' · ' + song.artist }}</span>
    <span v-if="song.queued" class="text-muted-foreground tabular-nums">{{ ' · ' + place }}</span>
    <template v-if="song.provider">
      <PlatformLogo data-song-brand :platform="song.provider" class="ml-2 inline size-6" />
      <span class="sr-only">{{ providerName(song.provider) }}</span>
    </template>
  </p>
  <p
    v-for="reply in replies"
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
</template>
