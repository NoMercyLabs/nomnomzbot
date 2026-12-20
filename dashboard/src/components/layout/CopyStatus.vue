<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What a copy did, for the screen reader always and for the eye when it failed: the button already
// shows Copied, but a failure needs words that say how to copy by hand.
defineProps<{ message: string; failed: boolean }>();
</script>

<template>
  <span
    data-copy-status
    role="status"
    :class="failed ? 'text-sm text-muted-foreground' : 'sr-only'"
  >{{ message }}</span>
</template>
