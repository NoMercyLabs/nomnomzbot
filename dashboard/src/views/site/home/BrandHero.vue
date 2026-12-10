<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The hero: a deep, glowing space with the bot's own overlays floating in 3D around one huge line, the way the
// reference sites Stoney sent (2026-12-09) float glowing objects around their title. Every floater is a picture of a
// widget the bot ships, rendered from its real source (scripts/capture-widgets.mjs), never a drawn look-alike. Near
// ones are big and sharp, far ones small and soft, and each leans toward a pointer near it alone.
import { useI18n } from 'vue-i18n';
import { ref, useTemplateRef } from 'vue';

import { useScreenFrom } from '@/composables/useLayout';

import { driftOf } from './drift';
import HomeSignIn from './HomeSignIn.vue';
import LiveWidget from './LiveWidget.vue';
import PointList from './PointList.vue';
import { savedArea } from './widgetArea';

type Floater = {
  // The live widget; its size comes from its measured area (heroWidth).
  widget: string;
  // Place in the hero, in percent of its box. Over 50 is measured from the right edge.
  x: number;
  y: number;
  // 1 is the front; smaller is further back (smaller, softer).
  depth: number;
  tilt: number;
  // Below xl there is no room beside the text, so the card sits in the empty band above or below it instead: x in
  // percent as above, and px from the hero's top (under the header) or from its bottom.
  band: {
    x: number;
    top?: number;
    bottom?: number;
  };
};

const { t } = useI18n();

// The hero's one widget scale: px per stream pixel at 1440 wide, growing with the window up to 1.8 times.
const HERO_SCALE = 0.36;

function heroWidth(widget: string): string | undefined {
  const area = savedArea(widget);

  if (!area)
    return undefined;

  const width = Math.round(area.width * HERO_SCALE);

  return `clamp(${width}px, ${width / 14.4}vw, ${width * 1.8}px)`;
}

const floaters: Floater[] = [
  {
    widget: 'socials',
    x: 5,
    y: 16,
    depth: 1,
    tilt: -6,
    band: { x: 4, top: 100 },
  },
  {
    widget: 'alerts-print',
    x: 96,
    y: 14,
    depth: 0.9,
    tilt: 5,
    band: { x: 96, top: 92 },
  },
  {
    widget: 'lucky_feather',
    x: 2,
    y: 52,
    depth: 0.6,
    tilt: 3,
    band: { x: 3, bottom: 120 },
  },
  {
    widget: 'now_playing-ink',
    x: 97,
    y: 58,
    depth: 1,
    tilt: -4,
    band: { x: 97, bottom: 140 },
  },
  {
    widget: 'sr_queue',
    x: 4,
    y: 68,
    depth: 0.75,
    tilt: 4,
    band: { x: 38, bottom: 110 },
  },
];

const wide = useScreenFrom('wide');
// Each card has its own input: where the pointer is from that card's own center. A card leans toward a pointer
// near it, more the closer it comes, and ignores one further than REACH (Stoney, 2026-12-09: "if i hover on the
// left side with my cursor i don't want the others on the right to move with it").
const REACH = 360;
const cards = useTemplateRef<HTMLElement[]>('cards');
const leans = ref<{ x: number; y: number }[]>([]);

function leanOfCard(card: HTMLElement, event: PointerEvent) {
  const box = card.getBoundingClientRect();
  const dx = event.clientX - (box.left + box.width / 2);
  const dy = event.clientY - (box.top + box.height / 2);
  const near = Math.max(0, 1 - Math.hypot(dx, dy) / REACH);

  return {
    x: (dx / REACH) * near,
    y: (dy / REACH) * near,
  };
}

function follow(event: PointerEvent): void {
  leans.value = (cards.value ?? []).map((card) => leanOfCard(card, event));
}

function rest(): void {
  leans.value = [];
}

function heightOf(floater: Floater): Record<string, string> {
  if (wide.value) {
    return { top: `${floater.y}%` };
  }

  return floater.band.top === undefined
    ? { bottom: `${floater.band.bottom ?? 0}px` }
    : { top: `${floater.band.top}px` };
}

function placeOf(floater: Floater, index: number): Record<string, string> {
  const lean = leans.value[index] ?? { x: 0, y: 0 };
  const shift = 40 * floater.depth;
  const x = wide.value
    ? floater.x
    : floater.band.x;

  // A card on the right half hangs from its right edge, so a long text grows inward and never off the screen.
  const side: Record<string, string> = x > 50
    ? { right: `${100 - x}%` }
    : { left: `${x}%` };

  return {
    ...side,
    ...heightOf(floater),
    '--tilt': `${floater.tilt}deg`,
    transform: `translate3d(${lean.x * shift}px, ${lean.y * shift}px, 0) scale(${0.6 + floater.depth * 0.4}) rotateY(${lean.x * 30}deg) rotateX(${-lean.y * 30}deg)`,
    filter: floater.depth < 0.6
      ? `blur(${(0.6 - floater.depth) * 4}px)`
      : 'none',
    opacity: `${0.55 + floater.depth * 0.45}`,
    zIndex: `${Math.round(floater.depth * 10)}`,
    animationDelay: `${index * -0.8}s`,
  };
}
</script>

<template>
  <section class="hero relative isolate overflow-hidden" @pointermove="follow" @pointerleave="rest">
    <div aria-hidden="true" class="pointer-events-none absolute inset-0 -z-10">
      <div class="glow-pink absolute -left-40 bottom-0 size-168 rounded-full blur-[120px]" />
      <div class="glow-lime absolute -right-32 -top-40 size-144 rounded-full blur-[140px]" />
      <div class="floor absolute inset-x-[-50%] bottom-[-10%] h-[55%]" />
      <!-- Fades the glows and the floor into the page, so the hero has no hard bottom edge. -->
      <div class="absolute inset-x-0 bottom-0 h-48 bg-linear-to-b from-transparent to-(--brand-bg)" />
    </div>

    <div aria-hidden="true" class="floaters pointer-events-none absolute inset-0 hidden md:block">
      <div
        v-for="(floater, index) in floaters"
        ref="cards"
        :key="index"
        class="floater absolute transition-transform duration-500 ease-out"
        :style="placeOf(floater, index)"
      >
        <div class="brand-bob" :style="driftOf(index)">
          <!-- Every floater shares one scale, so their text matches: its laptop size at 1440px wide, growing with a
               wider window up to 1.8 times. -->
          <LiveWidget class="widget" :name="floater.widget" fill :style="{ width: heroWidth(floater.widget) }" />
        </div>
      </div>
    </div>

    <div class="relative z-20 mx-auto flex min-h-[88vh] max-w-4xl flex-col items-center justify-center gap-8 px-6 py-24 text-center md:pb-64 md:pt-48 xl:pb-40 xl:pt-24 min-[112.5rem]:max-w-6xl"
         data-slot="hero"
    >
      <!-- The designer's app icon from the brand Figma. It already carries the mouth, so no second mouth goes beside it. -->
      <div aria-hidden="true" class="mascot brand-bob relative">
        <img src="/brand/appicon.webp"
             alt=""
             width="112"
             height="112"
             class="size-28 -rotate-6 rounded-xl"
        />
      </div>
      <h1 class="title text-balance text-6xl font-extrabold leading-[0.9] tracking-[-0.045em] sm:text-8xl min-[112.5rem]:text-[min(10rem,6.4vw)]">
        {{ t('site.home.hero.titleLead') }}
        <span class="accent">{{ t('site.home.hero.titleAccent') }}</span>
        {{ t('site.home.hero.titleTail') }}
      </h1>
      <p class="max-w-xl text-balance text-lg text-(--brand-muted)">{{ t('site.home.hero.subtitle') }}</p>
      <!-- What sets the bot apart, each one a claim a visitor can check. Left-aligned so the check marks line up. -->
      <PointList messages="site.home.hero.points" class="w-fit max-w-xl text-left font-bold" />
      <div class="flex flex-wrap items-center justify-center gap-4">
        <HomeSignIn size="lg" self-host-when-closed class="brand-button" />
        <a class="brand-button is-quiet" :href="t('site.home.githubUrl')" target="_blank" rel="noopener">{{
          t('site.home.viewSource')
        }}</a>
      </div>
      <p class="text-sm text-(--brand-muted)">{{ t('site.home.hero.finePrint') }}</p>
    </div>
  </section>
</template>

<style scoped>
.hero {
  background: var(--brand-hero);
  perspective: 1200px;
}
.glow-pink {
  background: color-mix(in srgb, #7b3fe4 50%, transparent);
}
.glow-lime {
  background: color-mix(in srgb, var(--brand-lime) 22%, transparent);
}
/* A glowing grid floor running into the distance, so the floating cards have a room to stand in. */
.floor {
  background:
    linear-gradient(color-mix(in srgb, var(--brand-lime) 35%, transparent) 1px, transparent 1px) 0 0 / 64px 64px,
    linear-gradient(90deg, color-mix(in srgb, var(--brand-lime) 35%, transparent) 1px, transparent 1px) 0 0 / 64px 64px;
  transform: perspective(500px) rotateX(62deg);
  transform-origin: bottom;
  mask-image: linear-gradient(to top, black, transparent 85%);
  opacity: 0.45;
}
.floaters {
  transform-style: preserve-3d;
}
/* The widget pictures are the real overlays; only a violet glow is added, so they float in the hero's light. */
.widget {
  height: auto;
  /* Below xl a card sits in a band above or below the text, a quarter of the window wide at most. From xl it never
     grows past the space beside the 56rem text column, less its own 5% inset and a little air. */
  max-width: 26vw;
}
@media (min-width: 1280px) {
  .widget {
    max-width: 20vw;
  }
}
/* From 1800px the text column is 72rem wide. */
@media (min-width: 1800px) {
  .widget {
    max-width: calc((100vw - 72rem) / 2 - 5vw - 1rem);
  }
}
.mascot {
  filter: drop-shadow(0 0 40px color-mix(in srgb, #7b3fe4 55%, transparent));
}
.mascot img:first-child {
  box-shadow:
    6px 6px 0 var(--brand-outline),
    0 0 80px color-mix(in srgb, #7b3fe4 70%, transparent);
}
.title {
  text-shadow: 0 0 80px color-mix(in srgb, #7b3fe4 60%, transparent);
}
/* In light mode the lime word becomes ink on a lime marker stroke, since lime type does not read on white. */
:root.light .accent {
  color: var(--brand-fg);
  text-shadow: none;
  background: linear-gradient(transparent 58%, var(--brand-lime) 58%, var(--brand-lime) 92%, transparent 92%);
}
.accent {
  color: var(--brand-lime);
  text-shadow:
    4px 4px 0 var(--brand-ink),
    0 0 50px color-mix(in srgb, var(--brand-lime) 60%, transparent);
}
</style>
