<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One quiet line in its own row above the box. It takes room from the chat and never lies over it.
defineProps<{ hint: string }>();
</script>

<template>
  <p data-argument-hint class="truncate px-[calc(--spacing(2.5)+1px)] text-sm text-muted-foreground">
    {{ hint }}
  </p>
</template>
