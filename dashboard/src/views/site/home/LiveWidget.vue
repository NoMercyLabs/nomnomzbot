<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One of the bot's real widgets on the homepage: its picture (scripts/capture-widgets.mjs,
// public/brand/widgets/<name>.webp). The first time it comes into view it slaps on like a sticker, a CSS
// animation that reduced motion turns off (brand.css). Stoney, 2026-12-09: "no video, just normal animations".
import { useIntersectionObserver } from '@vueuse/core';
import { ref, useTemplateRef } from 'vue';

defineProps<{ name: string }>();

const box = useTemplateRef<HTMLElement>('box');
const seen = ref(false);

const { stop } = useIntersectionObserver(box, ([entry]) => {
  if (!entry?.isIntersecting) {
    return;
  }

  seen.value = true;
  stop();
}, { threshold: 0.2 });
</script>

<template>
  <div ref="box" aria-hidden="true" :class="{ 'brand-slap': seen }" :style="{ opacity: seen ? undefined : 0 }">
    <img class="block h-auto w-full" :src="`/brand/widgets/${name}.webp`" alt="" loading="lazy">
  </div>
</template>
