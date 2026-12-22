<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The heading of one marketing section: a title and one line under it, in the same loud type as the feature
// headings above it (aaoa, 2026-12-10: "Run it your way" read smaller than every other heading). It draws only the
// heading, never the section around it.
defineProps<{
  title: string;
  description?: string;
}>();
</script>

<template>
  <div data-slot="section-heading" class="flex flex-col gap-4 md:max-w-2xl">
    <h2 class="text-balance text-4xl font-extrabold leading-[0.95] tracking-tight sm:text-6xl">
      {{ title }}
    </h2>
    <p v-if="description" class="text-balance text-lg text-(--brand-muted)">{{ description }}</p>
  </div>
</template>
