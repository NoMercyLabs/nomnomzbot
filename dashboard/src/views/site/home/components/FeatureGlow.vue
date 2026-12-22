<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The code editor's own screen (Stoney, 2026-12-22: "it doesn't really make the code editor shine ... a lot of
// empty space that we can utilize"). The real editor stands large and flat, so its parts are readable. The area's
// three points are message boxes placed freely around it, each with a drawn arrow to the part it talks about, and
// what else is inside lies in a loose pile beside it (Stoney, 2026-12-22: "where's the playfulness?").
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';
import type { PreviewArea } from '../preview/previewAreas';
import RealScreen from './RealScreen.vue';
import TagPile from './TagPile.vue';

const props = defineProps<{ area: PreviewArea }>();

// One message box per point, in the points' order: its look, where it stands, and the spot in editor-page.webp its
// arrow ends on, in percent of the picture (the settings form, the code, the live preview).
// The first stands in the left column; the other two hang over the picture's top and bottom edge.
const NOTES = [
  {
    look: 'brand-sticker',
    place: 'lg:col-start-1 lg:row-start-2 lg:ml-[10%] lg:-rotate-3',
    aim: 'left-[5%] top-[27%]',
  },
  {
    look: 'brand-print',
    place: 'lg:col-start-2 lg:row-start-1 lg:self-start lg:ml-[30%] lg:-mt-12 lg:rotate-2',
    aim: 'left-[44%] top-[34%]',
  },
  {
    look: 'brand-ink',
    place: 'lg:col-start-2 lg:row-start-3 lg:self-end lg:ml-[40%] lg:-mb-12 lg:-rotate-2',
    aim: 'left-[72%] top-[44%]',
  },
];
// The arrows bow their own way, so no two look stamped from one mold.
const links: PointerLink[] = [
  {
    from: '[data-note="0"]',
    to: '[data-aim="0"]',
    bend: -0.25,
  },
  {
    from: '[data-note="1"]',
    to: '[data-aim="1"]',
    bend: 0.3,
  },
  {
    from: '[data-note="2"]',
    to: '[data-aim="2"]',
    bend: 0.35,
  },
];
const { t, tm, rt } = useI18n();

function words(key: string) {
  return (tm(`site.home.areas.${props.area}.${key}`) as Parameters<typeof rt>[0][]).map((item) => rt(item));
}

// Each message box with its own point, so the template reads one whole note and guards nothing.
const notes = computed(() => {
  const points = words('points');

  return NOTES.flatMap((note, index) => {
    const text = points[index];

    return text
      ? [{ ...note, text }]
      : [];
  });
});
const extras = computed(() => words('extras'));
</script>

<template>
  <!-- A phone stacks the parts; from lg up they stand free around the picture, on a grid only they can see. -->
  <article
    :data-feature-group="area"
    class="relative flex flex-col gap-5 lg:grid lg:grid-cols-[minmax(0,0.33fr)_minmax(0,1fr)] lg:grid-rows-[auto_auto_auto]
      lg:items-center lg:gap-x-10 lg:gap-y-[clamp(1rem,3.5svh,2.5rem)]"
  >
    <PointerArrows :links="links" class="max-lg:hidden" />
    <h3
      class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-5xl
        lg:col-start-1 lg:row-start-1 lg:text-[clamp(2.25rem,6svh,4rem)]"
    >
      {{ t(`site.home.areas.${area}.headline`) }}
    </h3>
    <RealScreen
      :area="area"
      fit="calc(100svh - 13rem)"
      class="isolate lg:col-start-2 lg:row-span-3 lg:row-start-1"
    >
      <!-- list-order: one aim per message box, in the boxes' order -->
      <i
        v-for="(note, index) in NOTES"
        :key="note.aim"
        aria-hidden="true"
        :data-aim="index"
        class="absolute size-0"
        :class="note.aim"
      />
    </RealScreen>
    <!-- list-order: the points as written, each beside the part it talks about -->
    <p
      v-for="(note, index) in notes"
      :key="note.text"
      :data-note="index"
      class="note relative z-20 w-fit max-w-76 text-balance px-4 py-3 text-base/snug font-bold"
      :class="[note.look, note.place]"
    >
      <span data-slot="point">{{ note.text }}</span>
    </p>
    <div class="lg:col-start-1 lg:row-start-3 lg:self-end">
      <p class="brand-shout w-fit -rotate-2 text-xl">{{ t(`site.home.areas.${area}.extrasLabel`) }}</p>
      <TagPile :tags="extras" class="mt-3" />
    </div>
  </article>
</template>

<style scoped>
/* A message box keeps its look's own radius; the Print one is a poster, so its corners stay sharp. */
.note {
  transition: scale 300ms var(--brand-ease);
}
.note:hover {
  scale: 1.04;
}
</style>
