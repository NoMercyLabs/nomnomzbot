<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One live Twitch channel in a list you pick from: its picture, its name above what it streams, and how many watch.
defineProps<{
  name: string;
  image: string | null;
  game: string | null;
  // Null when Twitch did not say.
  viewers: number | null;
}>();
</script>

<template>
  <span data-live-channel class="flex w-full min-w-0 items-center gap-2 text-start">
    <img
      v-if="image"
      :src="image"
      alt=""
      class="size-8 flex-none rounded-full bg-muted object-cover"
    />
    <span
      v-else
      class="flex size-8 flex-none items-center justify-center rounded-full bg-muted text-xs text-muted-foreground uppercase"
      aria-hidden="true"
    >{{ name.charAt(0) }}</span>
    <span class="min-w-0 flex-1">
      <span class="block truncate text-sm">{{ name }}</span>
      <span v-if="game" class="block truncate text-xs text-muted-foreground">{{ game }}</span>
    </span>
    <span v-if="viewers !== null" class="flex-none text-xs text-muted-foreground tabular-nums">{{
      $t('common.liveChannel.viewers', { count: viewers, amount: $n(viewers) })
    }}</span>
  </span>
</template>
