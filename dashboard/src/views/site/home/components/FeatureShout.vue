<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One outcome told in giant type, edge to edge: the words stack solid and outlined. The poster build of the GenCell
// reference Stoney sent (2026-12-09). Under the words the commands are there to try (Stoney, 2026-12-22: "boring,
// dull ... should definitely get a better feature"): the visitor sends a command, sees the reply the streamer wrote
// with its helpers in braces, and the bot's answer in chat with each helper filled in. The commands are the sample
// channel's own, and their helpers are ones the bot knows (realCatalog.spec.ts checks them against the server's list).
import { useIntervalFn, usePreferredReducedMotion } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';
import type { PreviewArea } from '../preview/previewAreas';
import { type CustomCommand, sampleCustomCommands } from '../preview/sampleCommands';
import { BOT } from '../preview/sampleViewers';
import ChatFeedLine from './ChatFeedLine.vue';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';
import { replyParts } from './replyParts';

// The commands to try, each a different trick: plain text, another streamer's link, a counter, a dice roll.
const TRY = ['socials', 'so', 'deaths', 'love'];
const VIEWER = 'daisy_plays';
const TARGET = 'nite_owl22';
// What the bot knows when the command comes in. The sample channel's facts; a real channel fills in its own.
const FACTS = new Map([
  ['user.name', VIEWER],
  ['target.name', TARGET],
  ['target.link', `twitch.tv/${TARGET}`],
  ['channel', 'crumb_tv'],
]);
// The screen sends the next command by itself this often, until the visitor takes over.
const EVERY = 4500;
// How each button leans.
const LEAN = ['-rotate-3', 'rotate-2', '-rotate-1', 'rotate-3'];

defineProps<{ area: PreviewArea }>();

const { t, tm, rt } = useI18n();
const words = computed(() => (tm('site.home.shout') as Parameters<typeof rt>[0][]).map((word) => rt(word)));

const commands = TRY.flatMap((name) =>
  sampleCustomCommands.filter((command) => command.name === name));
// Always one command is sent, so the screen never stands empty: the first to try, to start with.
const picked = ref<CustomCommand>(commands[0] ?? sampleCustomCommands[0]);
// A counter counts, as it does in the bot: every !deaths is one more.
const deaths = ref(12);
const roll = ref(87);
// How many commands were sent, and when the last one was: the chat shows that moment and plays in anew each time.
const sent = ref(0);
const sentAt = ref(new Date());

function fill(helper: string): string {
  if (helper === 'count.deaths')
    return String(deaths.value);

  if (helper === 'random.number.100')
    return String(roll.value);

  return FACTS.get(helper) ?? '';
}

const written = computed(() => replyParts(picked.value.response));
const answer = computed(() => replyParts(picked.value.response, fill));
// A command about someone names them, as a viewer types it.
const typed = computed(() =>
  picked.value.response.includes('{target.')
    ? `!${picked.value.name} ${TARGET}`
    : `!${picked.value.name}`);
const links: PointerLink[] = [
  {
    from: '[data-reply-written]',
    to: '[data-reply-aim]',
    bend: -0.3,
  },
];

function send(command: CustomCommand): void {
  picked.value = command;

  deaths.value += command.name === 'deaths'
    ? 1
    : 0;

  roll.value = 1 + Math.floor(Math.random() * 100);
  sent.value += 1;
  sentAt.value = new Date();
}

// The commands play by themselves, one after the other (Stoney, 2026-12-22: "make them cycle automatically with a
// nice animation"). A visitor who points at the screen or sends one takes over; a visitor who asked for less
// motion gets a still screen and the buttons.
const calm = usePreferredReducedMotion();
const { pause, resume } = useIntervalFn(
  () => {
    const at = commands.findIndex((command) => command.name === picked.value.name);
    const next = commands[(at + 1) % commands.length];

    if (next) {
      send(next);
    }
  },
  EVERY,
  { immediate: calm.value !== 'reduce' },
);

function takeOver(command: CustomCommand): void {
  pause();
  send(command);
}

function letGo(): void {
  if (calm.value !== 'reduce') {
    resume();
  }
}
</script>

<template>
  <article
    :data-feature-group="area"
    class="grid gap-8 lg:grid-cols-[minmax(0,1.5fr)_minmax(22rem,1fr)] lg:items-end lg:gap-x-16"
    @pointerenter="pause"
    @pointerleave="letGo"
  >
    <!-- The words size from their own column, so the longest pair (Dutch "CHAT. COMMANDO'S.") never runs into the
         text. Two to a line from lg up, so the words, the text and the page share one screen. -->
    <p aria-hidden="true" class="shout select-none @container">
      <span
        v-for="(word, index) in words"
        :key="word"
        class="block lg:mr-[0.25em] lg:inline-block"
        :class="index % 2 === 1 ? 'hollow' : ''"
      >
        {{ word }}
      </span>
    </p>
    <!-- The words take their own width; the text sits at the right end of the row, a readable line wide. -->
    <div class="flex max-w-xl flex-col gap-4 lg:justify-self-end lg:pb-4">
      <h3 class="text-balance text-3xl font-extrabold tracking-tight min-[112.5rem]:text-5xl">
        {{ t(`site.home.areas.${area}.headline`) }}
      </h3>
      <PointList :messages="`site.home.areas.${area}.points`" class="text-(--brand-muted) min-[112.5rem]:text-xl" />
    </div>
    <div class="relative lg:col-span-2 lg:mx-8">
      <PointerArrows :links="links" class="max-lg:hidden" />
      <!-- The real commands page under the words, unframed: the page is its own frame. -->
      <RealScreen
        :area="area"
        :frames="TRY"
        :frame="picked.name"
        fit="calc(100svh - 27rem)"
        class="isolate opacity-80"
      />
      <!-- The commands to send, over the page's top left corner. -->
      <div class="mt-4 flex flex-wrap items-center gap-3 lg:absolute lg:left-0 lg:-top-6 lg:mt-0">
        <p class="brand-shout -rotate-2 text-lg">{{ t(`site.home.areas.${area}.play.hint`) }}</p>
        <!-- list-order: from the simplest trick to the richest -->
        <button
          v-for="(command, index) in commands"
          :key="command.name"
          type="button"
          data-demo
          :data-command="command.name"
          class="brand-tag font-mono text-[0.95rem]"
          :class="LEAN[index]"
          :aria-pressed="picked.name === command.name"
          @click="takeOver(command)"
        >
          {{ `!${command.name}` }}
        </button>
      </div>
      <!-- The reply as the streamer wrote it: helpers in braces. -->
      <div
        data-reply-written
        class="brand-print mt-4 px-4 py-3 lg:absolute lg:bottom-[8%] lg:left-[-2%] lg:mt-0 lg:w-[40%] lg:-rotate-2"
      >
        <p class="text-sm font-extrabold">{{ t(`site.home.areas.${area}.play.written`) }}</p>
        <Transition name="pop" mode="out-in">
          <p :key="picked.name" class="text-balance font-mono text-sm/relaxed">
            <!-- list-order: the pieces of the reply as written -->
            <span
              v-for="(part, index) in written"
              :key="index"
              :class="{ helper: part.helper }"
            >{{ part.text }}</span>
          </p>
        </Transition>
      </div>
      <!-- The chat: what the viewer typed and what the bot made of the reply. -->
      <div
        class="brand-ink relative mt-4 p-4 lg:absolute lg:right-[-2%] lg:top-[14%] lg:mt-0 lg:w-[46%] lg:rotate-2"
        data-reply-chat
        aria-live="polite"
      >
        <i data-reply-aim aria-hidden="true" class="absolute -left-4 top-2/3" />
        <!-- Each sent command plays into the chat anew: the viewer's line, then the bot's. -->
        <Transition name="pop" mode="out-in">
          <div :key="sent" class="flex flex-col gap-1.5">
            <ChatFeedLine :name="VIEWER" :at="sentAt">{{ typed }}</ChatFeedLine>
            <ChatFeedLine :name="BOT.name" :at="sentAt" class="answer">
              <!-- list-order: the pieces of the reply as written -->
              <span
                v-for="(part, index) in answer"
                :key="index"
                :class="{ filled: part.helper }"
              >{{ part.text }}</span>
            </ChatFeedLine>
            <p v-if="picked.isSpoken" class="spoken">{{ t(`site.home.areas.${area}.play.spoken`) }}</p>
          </div>
        </Transition>
      </div>
    </div>
  </article>
</template>

<style scoped>
/* A new command pops its words in: the old ones drop out fast, the new ones rise in with a small bounce, and the
   bot's answer follows the viewer's line a beat later, as in a live chat. */
.pop-enter-active {
  transition: opacity 250ms ease-out, translate 350ms var(--brand-ease), scale 350ms var(--brand-ease);
}
.pop-leave-active {
  transition: opacity 120ms ease-in;
}
.pop-enter-from {
  opacity: 0;
  translate: 0 0.6rem;
  scale: 0.96;
}
.pop-leave-to {
  opacity: 0;
}
.pop-enter-active .answer {
  animation: answer 700ms ease-out both;
}
@keyframes answer {
  0%,
  55% {
    opacity: 0;
    translate: 0 0.4rem;
  }
}
@media (prefers-reduced-motion: reduce) {
  .pop-enter-active,
  .pop-leave-active {
    transition: none;
  }
  .pop-enter-active .answer {
    animation: none;
  }
}
.shout {
  min-width: 0;
}
.shout > span {
  font-size: min(6.75rem, 13.5cqi);
}
/* Two words to a line: the longest pair sets the size. */
@media (min-width: 1024px) {
  .shout > span {
    font-size: min(5rem, 9.2cqi);
  }
}
.shout > span {
  font-weight: 800;
  line-height: 0.86;
  letter-spacing: -0.05em;
  text-transform: uppercase;
}
/* A helper stands out in the written reply, and so does what the bot put in its place. */
.helper {
  padding: 0.05rem 0.25rem;
  border-radius: 4px;
  background: var(--brand-ink);
  color: var(--brand-lime);
  font-weight: 800;
}
.filled {
  color: var(--brand-lime);
  font-weight: 800;
}
.spoken {
  width: fit-content;
  padding: 0.1rem 0.6rem;
  border-radius: calc(var(--radius-xl) - 1rem);
  background: color-mix(in srgb, var(--brand-paper) 18%, transparent);
  font-weight: 800;
}
/* The fill in the page color paints over the inner half of a double-width stroke, so the outline shows only the
   letter's edge, not the seams where the font's strokes overlap inside M, A, N and D. */
.hollow {
  color: var(--brand-bg);
  -webkit-text-stroke: 4px var(--brand-stroke);
  paint-order: stroke fill;
}
</style>
