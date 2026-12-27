<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A way out that few people need, at the bottom of a public task card: small muted text that may wrap. It
// underlines only under the pointer: a button never carries a standing underline (structure.spec.ts).
</script>

<template>
  <button
    type="button"
    data-slot="quiet-link"
    class="min-h-(--hit) cursor-pointer rounded-md text-center text-sm text-balance text-muted-foreground underline-offset-4 hover:text-foreground hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring disabled:pointer-events-none disabled:opacity-65"
  >
    <slot />
  </button>
</template>
