<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The analytics screen, to play with (Stoney, 2026-12-22: "should be way more feature rich ... very plain and
// boring"). The star is the dashboard's "when chat is busy" grid: point at an hour and a note says how busy it was.
// Around it stand the numbers the analytics page counts, for the range the visitor picks, and a pile of what else it
// keeps. Every number comes from the sample channel the page's other pictures show (preview/replies/analytics.ts);
// the grid's math is the dashboard's own (chatFacts.ts).
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { ANALYTICS_RANGES, type AnalyticsRange } from '@/api/analytics';
import {
  HOURS,
  WEEK,
  busiestCell,
  dayName,
  heatLevel,
  hourName,
  linesAt,
} from '@/views/dashboard/analytics/chatFacts';

import PointerArrows from '../../components/PointerArrows.vue';
import type { PointerLink } from '../../components/pointerPath';
import type { PreviewArea } from '../preview/previewAreas';
import { sampleChatHours, sampleDays } from '../preview/replies/analytics';
import PointList from './PointList.vue';
import RealScreen from './RealScreen.vue';
import TagPile from './TagPile.vue';

type Spot = { day: number; hour: number };

const props = defineProps<{ area: PreviewArea }>();

const { t, tm, rt, n, locale } = useI18n();

const RANGES = Object.keys(ANALYTICS_RANGES) as AnalyticsRange[];
// The sample grid holds 30 days of chat; a longer range holds that many times more.
const GRID_DAYS = 30;
// Where each number stands around the grid, and how it leans.
const STAMPS = [
  'lg:left-[1%] lg:top-0 lg:-rotate-3',
  'lg:left-[22%] lg:top-4 lg:rotate-2',
  'lg:left-[-3%] lg:top-[40%] lg:rotate-2',
  'lg:left-[2%] lg:bottom-[3%] lg:-rotate-2',
];

const range = ref<AnalyticsRange>('r30');
const cells = sampleChatHours.cells;
const most = Math.max(...cells.map((cell) => cell.messages));
const busiest = busiestCell(cells);
// The hour the note talks about: the busiest one until the visitor points at another.
const spot = ref<Spot>({ day: Number(busiest?.dayOfWeek ?? 0), hour: Number(busiest?.hour ?? 0) });

const days = computed(() => sampleDays.slice(-ANALYTICS_RANGES[range.value]));
const streamed = computed(() => days.value.filter((day) => day.totalMessages > 0));

function total(key: 'totalMessages' | 'newFollowers'): number {
  return days.value.reduce((sum, day) => sum + day[key], 0);
}

// list-order: as the analytics page shows its numbers
const stamps = computed(() => [
  { key: 'streams', value: streamed.value.length },
  { key: 'chat', value: total('totalMessages') },
  { key: 'follows', value: total('newFollowers') },
  { key: 'peak', value: Math.max(...streamed.value.map((day) => day.peakViewers ?? 0)) },
]);

function tone(day: number, hour: number): string {
  return `heat-${heatLevel(linesAt(cells, day, hour), most)}`;
}

const spotName = computed(() =>
  t(`site.home.areas.${props.area}.play.cell`, {
    day: dayName(spot.value.day, 'long', locale.value),
    from: hourName(spot.value.hour, locale.value),
    to: hourName((spot.value.hour + 1) % 24, locale.value),
  }));
const spotLines = computed(() => {
  const inGrid = linesAt(cells, spot.value.day, spot.value.hour);

  return Math.round(inGrid * (ANALYTICS_RANGES[range.value] / GRID_DAYS));
});
const links = computed<PointerLink[]>(() => [
  {
    from: '[data-pulse-note]',
    to: `[data-cell="${spot.value.day}-${spot.value.hour}"]`,
    bend: 0.25,
  },
]);
const extras = computed(() =>
  (tm(`site.home.areas.${props.area}.play.extras`) as Parameters<typeof rt>[0][]).map((item) => rt(item)));
</script>

<template>
  <!-- One screen: the words, the range and what else is counted on the left; the grid and its numbers beside them. -->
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
      <div class="flex flex-wrap items-center gap-3">
        <p class="brand-shout w-fit -rotate-2 text-lg">{{ t(`site.home.areas.${area}.play.rangeLabel`) }}</p>
        <!-- list-order: from the shortest range to the longest -->
        <button
          v-for="option in RANGES"
          :key="option"
          type="button"
          data-demo
          :data-range="option"
          class="brand-tag"
          :aria-pressed="range === option"
          @click="range = option"
        >
          {{ t(`site.home.areas.${area}.play.ranges.${option}`) }}
        </button>
      </div>
      <div>
        <p class="brand-shout w-fit rotate-1 text-lg">{{ t(`site.home.areas.${area}.play.extrasLabel`) }}</p>
        <TagPile :tags="extras" class="mt-3" />
      </div>
      <!-- What comes after this: said as a plan, not as a feature. -->
      <p class="text-balance text-sm text-(--brand-muted)" data-pulse-next>
        <b>{{ t(`site.home.areas.${area}.play.next.label`) }}</b>
        {{ t(`site.home.areas.${area}.play.next.text`) }}
      </p>
    </div>
    <div class="relative lg:py-10">
      <!-- The real analytics page stands behind the play. -->
      <RealScreen :area="area" fit="calc(100svh - 13rem)" class="isolate opacity-80" />
      <!-- When chat is busy: a row per weekday, a cell per hour, brighter for more chat. -->
      <div
        class="brand-sticker mt-4 p-4 lg:absolute lg:bottom-0 lg:right-[-1%] lg:mt-0 lg:w-[70%] lg:-rotate-1"
        data-pulse-grid
      >
        <div
          role="img"
          :aria-label="t(`site.home.areas.${area}.play.grid`)"
          class="grid grid-cols-[auto_repeat(24,minmax(0,1fr))] items-center gap-1"
        >
          <span />
          <!-- list-order: the hours of the day -->
          <span v-for="hour in HOURS" :key="`h${hour}`" class="hour text-xs text-(--brand-card-muted)">
            <template v-if="hour % 6 === 0">{{ hourName(hour, locale, true) }}</template>
          </span>
          <!-- list-order: the week from Monday, each day's hours in order -->
          <template v-for="day in WEEK" :key="day">
            <span class="pr-2 text-xs font-bold text-(--brand-card-muted)">{{ dayName(day, 'short', locale) }}</span>
            <span
              v-for="hour in HOURS"
              :key="`${day}-${hour}`"
              :data-cell="`${day}-${hour}`"
              class="cell"
              :class="[tone(day, hour), { 'is-spot': spot.day === day && spot.hour === hour }]"
              @pointerenter="spot = { day, hour }"
              @click="spot = { day, hour }"
            />
          </template>
        </div>
      </div>
      <!-- What the pointed hour held. -->
      <p
        data-pulse-note
        class="brand-print mt-4 px-4 py-3 font-extrabold lg:absolute lg:right-[3%] lg:top-0 lg:mt-0 lg:rotate-2"
        aria-live="polite"
      >
        <span class="block text-sm">{{ spotName }}</span>
        <span class="block text-2xl">{{ n(spotLines) }} {{ t(`site.home.areas.${area}.play.lines`) }}</span>
      </p>
      <!-- list-order: as the analytics page shows its numbers -->
      <ul class="contents">
        <li
          v-for="(stamp, index) in stamps"
          :key="stamp.key"
          :data-stamp="stamp.key"
          class="stamp brand-ink mt-3 w-fit px-4 py-2 lg:absolute lg:mt-0"
          :class="STAMPS[index]"
        >
          <span class="block text-2xl font-extrabold tabular-nums">{{ n(stamp.value) }}</span>
          <span class="block text-sm font-bold opacity-75">
            {{ t(`site.home.areas.${area}.play.kpi.${stamp.key}`) }}
          </span>
        </li>
      </ul>
    </div>
  </article>
</template>

<style scoped>
/* An hour's name is wider than its cell: it stays on one line and runs on over the cells after it. */
.hour {
  width: 0;
  white-space: nowrap;
}
.cell {
  aspect-ratio: 1;
  border-radius: 4px;
  transition: scale 150ms var(--brand-ease);
}
.heat-0 {
  background: color-mix(in srgb, var(--brand-card-fg) 8%, transparent);
}
.heat-1 {
  background: color-mix(in srgb, var(--brand-violet) 55%, transparent);
}
.heat-2 {
  background: var(--brand-violet);
}
.heat-3 {
  background: var(--brand-pink);
}
/* The pointed hour stands out of the grid. */
.cell.is-spot {
  scale: 1.5;
  outline: 3px solid var(--brand-card-fg);
}
.stamp {
  transition: scale 300ms var(--brand-ease);
}
.stamp:hover {
  scale: 1.06;
}
</style>
