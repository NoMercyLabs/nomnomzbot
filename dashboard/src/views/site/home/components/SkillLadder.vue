<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The road from a first stream to full control, as four rising steps: the same overlay picked, tuned, dragged and
// written. Stoney, 2026-12-22: "making advanced stuff just as easy as getting started". A drawn hop leads from each
// step up to the next.
import { useI18n } from 'vue-i18n';

import CodeLine from '../../components/CodeLine.vue';
import { CODE_COLORS, useCodeTokens } from '../../components/codeTokens';
import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';

const { t } = useI18n();

const ladder = ['pick', 'tune', 'drag', 'code'] as const;
// How far each card leans, in degrees.
const LEAN = [-2, 1.5, -1, 2];
// A hop from the top of each step to the top of the next, bowed upward.
const hops: PointerLink[] = ladder.slice(1).map((step, index) => ({
  from: `[data-ladder-step="${ladder[index]}"] [data-hop="off"]`,
  to: `[data-ladder-step="${step}"] [data-hop="on"]`,
  bend: -0.4,
}));
// The accent colors a streamer can give the overlay in its settings form.
const swatches = ['var(--brand-pink)', 'var(--brand-lime)', 'var(--brand-violet)'];
// The overlay as picked, and in the lime look it keeps from the step where it is tuned.
const pictures = {
  pick: '/brand/widgets/now_playing.webp',
  tune: '/brand/widgets/now_playing-print.webp',
  drag: '/brand/widgets/now_playing-print.webp',
};
// The picked color: the lime one.
const PICKED = 1;
// What the Now Playing overlay looks like as code, with the bot's real calls: code, not words, so not translated.
const snippet = [
  '<script setup lang="ts">',
  'const settings = NomNomz.defineSettings({',
  '  showArt: field.toggle(true, {',
  '    label: \'Show album art\',',
  '  }),',
  '});',
  'const song = ref<NowPlaying>();',
  '',
  'NomNomz.on(\'music.nowPlaying\', (now) => {',
  '  song.value = now;',
  '});',
  '</' + 'script>',
  '',
  '<template>',
  '  <div v-if="song" class="nnz-card song">',
  '    <img',
  '      v-if="settings.showArt"',
  '      :src="song.albumArtUrl"',
  '      alt=""',
  '    >',
  '    <b>{{ song.title }}</b>',
  '  </div>',
  '</template>',
].join('\n');
const colored = useCodeTokens(snippet, 'vue');
</script>

<template>
  <div
    class="relative flex flex-col gap-[clamp(0.75rem,2.5svh,2rem)] lg:pb-[clamp(0rem,20svh-9rem,3rem)]"
    data-skill-ladder
  >
    <PointerArrows :links="hops" class="max-lg:hidden" />
    <h2
      class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-[clamp(2.5rem,7svh,3.75rem)]"
    >
      {{ t('site.home.ladder.title') }}
    </h2>
    <!-- list-order: the steps climb from the first day to full control -->
    <ol class="stairs grid items-start gap-x-7 lg:items-center gap-y-6 md:grid-cols-2 lg:grid-cols-[1fr_1fr_1fr_1.3fr]">
      <li
        v-for="(step, index) in ladder"
        :key="step"
        :data-ladder-step="step"
        class="brand-sticker relative flex flex-col gap-2 p-3 pb-5 [&>span]:px-2"
        :style="{ '--rise': `${ladder.length - 1 - index}`, 'transform': `rotate(${LEAN[index]}deg)` }"
      >
        <!-- Where a hop lands on this step and where the next one takes off. -->
        <i aria-hidden="true" data-hop="on" class="absolute left-[30%] top-[-0.9rem] size-0" />
        <i aria-hidden="true" data-hop="off" class="absolute right-[22%] top-[-0.6rem] size-0" />
        <!-- The same overlay on every step: as picked, as tuned, as dragged, as written. -->
        <div
          v-if="step === 'code'"
          aria-hidden="true"
          class="shot code mb-2 overflow-hidden p-3 text-left font-mono"
          :style="{ background: CODE_COLORS.background, color: CODE_COLORS.text }"
        >
          <!-- list-order: the lines of the code as written -->
          <CodeLine v-for="(tokens, at) in colored" :key="at" :tokens="tokens" />
        </div>
        <div
          v-else
          aria-hidden="true"
          class="shot mb-2 flex h-[clamp(5.5rem,15svh,8rem)] flex-col items-center justify-center gap-2 overflow-hidden px-4"
        >
          <div class="relative" :class="{ held: step === 'drag' }">
            <img
              :src="pictures[step]"
              alt=""
              loading="lazy"
              class="h-14 w-auto"
            >
            <template v-if="step === 'drag'">
              <i class="grip left-0 top-0" /><i class="grip right-0 top-0" />
              <i class="grip bottom-0 left-0" /><i class="grip bottom-0 right-0" />
            </template>
          </div>
          <!-- list-order: the swatches in the order the accent picker shows them -->
          <div v-if="step === 'tune'" class="flex items-center gap-2">
            <i
              v-for="(swatch, at) in swatches"
              :key="swatch"
              class="swatch"
              :class="{ 'is-picked': at === PICKED }"
              :style="{ background: swatch }"
            />
            <i class="switch" />
          </div>
        </div>
        <span class="text-sm font-bold text-(--brand-card-muted)">{{ t(`site.home.ladder.steps.${step}.when`) }}</span>
        <span class="text-2xl font-extrabold tracking-tight">{{ t(`site.home.ladder.steps.${step}.title`) }}</span>
        <span class="text-(--brand-card-muted)">{{ t(`site.home.ladder.steps.${step}.text`) }}</span>
      </li>
    </ol>
    <!-- Under the short cards, in the height the tall code card leaves free, so it costs the screen no row. -->
    <p class="text-lg font-bold lg:absolute lg:bottom-0 lg:left-0 lg:-rotate-1">{{ t('site.home.ladder.promise') }}</p>
  </div>
</template>

<style scoped>
/* The steps climb around the middle of the tall code card: the first stands a step under it, the third a step over
   it, so the short cards use the height beside the code and do not crowd the heading (Stoney, 2026-12-22: "too
   butt up against the heading"). A phone stacks them flat. */
@media (min-width: 1024px) {
  .stairs > li:not(:last-child) {
    translate: 0 calc((var(--rise) - 2) * clamp(1rem, 4.5svh, 3.5rem));
  }
}
/* The code step shows a whole small overlay: its type shrinks with the window so all of it stays in view. */
.code {
  font-size: clamp(0.5rem, 1.1svh, 0.72rem);
  line-height: 1.35;
}
/* The settings form in small: three accent colors, one picked, and a switch that is on. */
.swatch {
  width: 1.1rem;
  aspect-ratio: 1;
  border: 2px solid var(--brand-outline);
  border-radius: 9999px;
}
.swatch.is-picked {
  outline: 2px solid var(--brand-fg);
  outline-offset: 2px;
}
.switch {
  position: relative;
  width: 2rem;
  height: 1.1rem;
  margin-left: 0.5rem;
  border-radius: 9999px;
  background: var(--brand-fg);
}
.switch::after {
  content: '';
  position: absolute;
  top: 2px;
  right: 2px;
  bottom: 2px;
  aspect-ratio: 1;
  border-radius: 9999px;
  background: var(--brand-bg);
}
/* The inner panel's corners follow the card's: the card's radius minus its border and its padding. */
.shot {
  background: var(--brand-bg);
  color: var(--brand-fg);
  border-radius: max(0px, calc(var(--radius-xl) - 4px - 0.75rem));
}
/* The frame a picked source gets while it is dragged, in the page's pink. */
.held {
  outline: 2px solid var(--brand-pink);
  rotate: -3deg;
  translate: 0.5rem -0.25rem;
}
.grip {
  position: absolute;
  width: 7px;
  height: 7px;
  margin: -3.5px;
  background: var(--brand-pink);
}
</style>
