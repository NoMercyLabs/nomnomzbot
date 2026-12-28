<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Each public page places the language picker in its own header.
import SkipLink from '@/components/layout/SkipLink.vue';
</script>

<template>
  <div class="min-h-svh bg-background text-foreground">
    <SkipLink />
    <RouterView />
  </div>
</template>
