<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Spam defense as a flow to play (Stoney, 2026-12-22: "making it a real flow, like actually showing if I click on
// one ... I get to see what actually happens"). The visitor picks who posts, and the chat shows what the bot does,
// as the bot's own code does it (SpamEnforcement.Decide and SpamEnforcementExecutor):
// - a seller's advert for followers next to a shop link is certain spam: removed, and the account banned at once,
//   with no warning and no timeout;
// - a link from a viewer who has not earned links is removed and held for a moderator; the account is untouched;
// - a regular who has earned links posts freely.
// In watch-only mode nothing is touched, and the bot notes what it would have done.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';
import type { PreviewArea } from '../preview/previewAreas';
import ChatFeedLine from './ChatFeedLine.vue';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';

// Who can post, from the hardest answer to none at all.
const CAST = ['seller', 'newcomer', 'regular'] as const;

type Poster = (typeof CAST)[number];

type Post = {
  id: number;
  poster: Poster;
  watching: boolean;
  at: Date;
};

// The chat card shows the last few messages, so it keeps its place on the screen.
const SHOWN = 3;
// How each button leans.
const LEAN = ['-rotate-2', 'rotate-1', '-rotate-1'];

defineProps<{ area: PreviewArea }>();

const { t } = useI18n();

const posts = ref<Post[]>([]);
const watchOnly = ref(false);
const latest = computed(() => posts.value.at(-1));
// The arrow runs from the picked poster to their new line in the chat.
const links = computed<PointerLink[]>(() =>
  latest.value
    ? [
        {
          from: `[data-cast="${latest.value.poster}"]`,
          to: `[data-post="${latest.value.id}"] [data-aim]`,
          bend: -0.3,
        },
      ]
    : []);

function post(poster: Poster): void {
  const id = (latest.value?.id ?? 0) + 1;

  posts.value = [...posts.value, {
    id,
    poster,
    watching: watchOnly.value,
    at: new Date(),
  }].slice(-SHOWN);
}

// A regular's message stays; the others go, unless the bot only watches.
function isRemoved(item: Post): boolean {
  return item.poster !== 'regular' && !item.watching;
}

function verdictKey(item: Post): string {
  return item.watching
    ? 'watched'
    : 'acted';
}
</script>

<template>
  <!-- One screen: the words and who can post on the left; the chat, the reason and the real page beside them. -->
  <article
    :data-feature-group="area"
    class="relative grid items-center gap-x-10 gap-y-8 lg:grid-cols-[minmax(0,0.42fr)_minmax(0,1fr)]"
  >
    <PointerArrows :links="links" class="max-lg:hidden" />
    <div class="flex flex-col gap-[clamp(0.75rem,2.5svh,1.5rem)]">
      <h3
        class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-5xl
          lg:text-[clamp(2.25rem,6svh,4rem)]"
      >
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="text-base text-(--brand-muted) sm:text-lg" />
      <p class="brand-shout w-fit -rotate-2 text-lg">{{ t(`site.home.areas.${area}.play.hint`) }}</p>
      <div class="flex flex-wrap items-center gap-x-3 gap-y-4">
        <!-- list-order: from the hardest answer of the bot to none at all -->
        <button
          v-for="(poster, index) in CAST"
          :key="poster"
          type="button"
          data-demo
          :data-cast="poster"
          class="cast brand-sticker is-lift px-4 py-2 text-left font-extrabold"
          :class="LEAN[index]"
          @click="post(poster)"
        >
          {{ t(`site.home.areas.${area}.play.cast.${poster}.who`) }}
        </button>
        <button
          type="button"
          data-demo
          data-watch
          class="brand-tag rotate-2"
          :aria-pressed="watchOnly"
          @click="watchOnly = !watchOnly"
        >
          {{ t(`site.home.areas.${area}.play.watch`) }}
        </button>
      </div>
    </div>
    <div class="relative lg:py-10">
      <!-- The real moderation page stands behind the play. -->
      <RealScreen :area="area" fit="calc(100svh - 13rem)" class="isolate opacity-80" />
      <!-- Why the bot did it, for the newest message. -->
      <p
        v-if="latest"
        data-why
        class="brand-print mt-4 px-4 py-3 text-balance font-extrabold lg:absolute lg:left-[3%] lg:top-0 lg:mt-0
          lg:w-[46%] lg:-rotate-2"
      >
        {{ t(`site.home.areas.${area}.play.cast.${latest.poster}.why`) }}
      </p>
      <!-- The chat: every message, and under it what the bot did about it. -->
      <div
        class="chat brand-ink mt-4 flex flex-col gap-1.5 p-4 text-sm lg:absolute lg:bottom-0 lg:right-[-1%] lg:mt-0
          lg:w-[54%] lg:rotate-2"
        data-chat
        aria-live="polite"
      >
        <p v-if="!latest" class="opacity-60">{{ t(`site.home.areas.${area}.play.quiet`) }}</p>
        <!-- list-order: the messages in the order they were posted -->
        <template v-for="item in posts" :key="item.id">
          <div :data-post="item.id" class="relative">
            <i data-aim aria-hidden="true" class="absolute -left-8 top-1/2" />
            <ChatFeedLine
              :name="t(`site.home.areas.${area}.play.cast.${item.poster}.name`)"
              :at="item.at"
              :removed="isRemoved(item)"
            >
              {{ t(`site.home.areas.${area}.play.cast.${item.poster}.text`) }}
            </ChatFeedLine>
          </div>
          <p class="verdict" :class="{ 'is-plain': !isRemoved(item) }" :data-verdict="item.poster">
            {{ t(`site.home.areas.${area}.play.cast.${item.poster}.${verdictKey(item)}`) }}
          </p>
        </template>
      </div>
    </div>
  </article>
</template>

<style scoped>
/* The posters are this screen's toy, not the page's call to action: stickers, not the pink pill. */
.cast {
  cursor: pointer;
}
/* What the bot did: a line of its log under the message, lime when it acted, plain when it left the message. */
.verdict {
  width: fit-content;
  padding: 0.1rem 0.6rem;
  border-radius: calc(var(--radius-xl) - 1rem);
  background: var(--brand-lime);
  color: var(--brand-ink);
  font-weight: 800;
}
.verdict.is-plain {
  background: color-mix(in srgb, var(--brand-paper) 18%, transparent);
  color: var(--brand-paper);
}
</style>
