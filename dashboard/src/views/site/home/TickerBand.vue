<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<!-- list-sort-exempt: decorative marquee on the home page, the items repeat in their authored order. -->
<script setup lang="ts">
// A band of things the bot just did, sliding past under the hero, so the page feels like a stream that is live.
// The list runs twice in a row so the loop has no seam; with reduced motion it stands still.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

const { tm, rt } = useI18n();
const items = computed(() => (tm('site.home.ticker') as Parameters<typeof rt>[0][]).map((item) => rt(item)));
</script>

<template>
  <div
    class="relative overflow-hidden py-2 mask-[linear-gradient(to_right,transparent,black_12%,black_88%,transparent)]"
    data-ticker
  >
    <ul class="ticker flex w-max gap-3">
      <!-- list-order: a sliding band; the sequence is the written one, run twice so the loop has no seam -->
      <li
        v-for="(item, index) in [...items, ...items]"
        :key="index"
        :aria-hidden="index >= items.length"
        class="flex shrink-0 items-center gap-2 rounded-full border bg-card/70 px-4 py-1.5 text-sm"
      >
        <span aria-hidden="true" class="size-1.5 rounded-full bg-(--brand-lime)" />
        {{ item }}
      </li>
    </ul>
  </div>
</template>

<style scoped>
.ticker {
  animation: ticker 40s linear infinite;
}
.ticker:hover {
  animation-play-state: paused;
}
@keyframes ticker {
  to {
    transform: translateX(calc(-50% - 0.375rem));
  }
}
@media (prefers-reduced-motion: reduce) {
  .ticker {
    animation: none;
  }
}
</style>
