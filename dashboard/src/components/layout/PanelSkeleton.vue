<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The shape of what a panel is loading, in the size it will have: rows of a list, one chart under its takeaway
// line (see ChartPanel), or stat tiles (see StatTile). count is how many rows or tiles.
import StatStrip from '@/components/layout/StatStrip.vue';
import { Skeleton } from '@/components/ui/skeleton';

export type SkeletonShape = 'list' | 'chart' | 'tiles';

defineProps<{ shape: SkeletonShape; count: number }>();
</script>

<template>
  <div v-if="shape === 'chart'" data-shape="chart" class="grid gap-3">
    <Skeleton class="h-5 w-2/3" />
    <Skeleton class="h-52 w-full" />
  </div>
  <StatStrip v-else-if="shape === 'tiles'" data-shape="tiles">
    <Skeleton v-for="tile in count" :key="tile" class="h-28 rounded-lg" />
  </StatStrip>
  <div v-else data-shape="list" class="grid gap-2">
    <Skeleton v-for="row in count" :key="row" class="h-11 rounded-xl" />
  </div>
</template>
