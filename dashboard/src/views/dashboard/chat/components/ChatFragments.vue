<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one renderer of a message's fragments: emote images, posted html, mentions and plain words.
// A chat line and a redemption's input both draw through it, so the same words look the same.
// The parent sets --emote-h and --line-h (see emoteVars).
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChatLine } from '@/api/chat';
import AssetCardPopover from '@/components/layout/AssetCard.vue';
import {
  emoteCard,
  emoteFrames,
  smallestUrl,
  type AssetCard,
  type EmoteImages,
} from '@/lib/assetCards';
import { purifyChatHtml } from '@/lib/html';

import { shownNameColor, type ChatDisplay } from '../chatDisplay';
import { useBrokenImages } from '../chatBrokenImages';
import { textParts } from '../chatLinks';
import ChatLink from './ChatLink.vue';
import MessageWords from './MessageWords.vue';

const props = defineProps<{
  fragments: ChatLine['fragments'];
  display: ChatDisplay;
  me: string | null;
  // A removed message keeps its words but opens nothing.
  removed?: boolean;
}>();

const emit = defineEmits<{
  image: [event: MouseEvent];
}>();

const { t } = useI18n();
const { addresses: brokenAddresses, onError: onImageError } = useBrokenImages();

function parts(text: string): ReturnType<typeof textParts> {
  const me = props.display.mentions
    ? props.me
    : null;

  return textParts(text, me, props.display.links && !props.removed);
}

const textOf = computed(() =>
  props.fragments.map((fragment) =>
    parts(fragment.text)));
const ending = computed(() =>
  textOf.value.at(-1)?.at(-1));

// One card per emote fragment, by its place in the line; a fragment with no emote image has none.
const emoteCards = computed<(AssetCard | null)[]>(() =>
  props.fragments.map((fragment) =>
    emoteCard(fragment, t)));

function emoteUrl(emote: EmoteImages): string | undefined {
  return smallestUrl(emoteFrames(emote));
}

function cheermoteUrl(fragment: ChatLine['fragments'][number]): string | undefined {
  return fragment.cheermote?.urls
    ? smallestUrl(fragment.cheermote.urls)
    : undefined;
}
</script>

<template>
  <template v-for="(fragment, at) in fragments" :key="at">
    <AssetCardPopover
      v-if="fragment.emote && emoteUrl(fragment.emote) && emoteCards[at]"
      :label="$t('asset.emoteLabel', { name: fragment.text })"
      :title="emoteCards[at]!.title"
      :image="emoteCards[at]!.image"
      :facts="emoteCards[at]!.facts"
      :people="emoteCards[at]!.people"
      :link="emoteCards[at]!.link"
      class="mx-0.5 my-[calc((var(--line-h)-var(--emote-h))/2)]"
    >
      <img
        data-emote
        :src="emoteUrl(fragment.emote)"
        :alt="fragment.text"
        class="inline-block h-(--emote-h)"
      />
    </AssetCardPopover>
    <img
      v-else-if="cheermoteUrl(fragment)"
      data-cheermote
      :src="cheermoteUrl(fragment)"
      :alt="fragment.text"
      class="mx-0.5 inline-block h-(--emote-h) align-middle"
    />
    <span
      v-else-if="fragment.type === 'html' && display.htmlAsText"
      data-html
    >{{ fragment.text }}</span>
    <template v-else-if="fragment.type === 'html'">
      <span
        data-html
        class="[&_.emote]:mx-0.5 [&_.emote]:my-[calc((var(--line-h)-var(--emote-h))/2)] [&_.emote]:inline-block [&_.emote]:h-(--emote-h) [&_.emote]:align-top [&_img]:max-h-32 [&_img:not(.emote)]:cursor-zoom-in"
        @click="emit('image', $event)"
        @error.capture="onImageError($event, at)"
        v-html="purifyChatHtml(fragment.text)"
      />
      <ChatLink v-for="address in brokenAddresses[at]" :key="address" :href="address" />
    </template>
    <span
      v-else-if="fragment.type === 'mention' && fragment.mention"
      data-mention-tag
      class="font-bold"
      :style="{ color: shownNameColor(fragment.mention.color, display.nameColors) }"
    >{{ fragment.text }}</span>
    <template v-else>
      <template v-for="(part, slot) in textOf[at]" :key="slot">
        <ChatLink v-if="part.href" :href="part.href" />
        <mark v-else-if="part.mention" data-mention class="bg-transparent font-bold text-foreground">{{ part.text }}</mark>
        <span v-else-if="part.at" data-mention-tag class="font-bold">{{ part.text }}</span>
        <MessageWords v-else-if="part === ending" :text="part.text" />
        <template v-else>{{ part.text }}</template>
      </template>
    </template>
  </template>
</template>
