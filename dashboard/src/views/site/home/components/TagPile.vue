<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A loose pile of short tags: what else a part of the bot holds, beside its main three points. Every tag leans and
// sits a little off the line; every third is a paper one.
import { tagHeap } from '../../components/tagHeap';

defineProps<{ tags: string[] }>();
</script>

<template>
  <!-- list-order: as the caller gives them, from what every streamer meets first to what only a few look for -->
  <ul class="flex flex-wrap gap-x-2.5 gap-y-3">
    <li
      v-for="(tag, index) in tags"
      :key="tag"
      data-tag
      class="brand-tag"
      :class="{ 'is-paper': index % 3 === 1 }"
      :style="tagHeap(index)"
    >
      {{ tag }}
    </li>
  </ul>
</template>
