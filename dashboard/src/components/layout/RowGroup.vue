<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The V22 grouped list: items that belong together sit on the muted surface, a 1px divider
// (foreground at 10%) between them. The box is the xl radius with 4px padding, so a row inside is xl - 4.
// Inside a PanelCard the panel is the box already: there the group is only its rows and dividers. A padded panel
// (data-panel-rows="pad") has 16px around its body, so the group reaches 8px out and its text stays under the title.
</script>

<template>
  <div
    class="rounded-xl border border-border bg-muted p-1 in-data-panel-rows:rounded-none in-data-panel-rows:border-0 in-data-panel-rows:bg-transparent in-data-panel-rows:p-0 in-data-[panel-rows=pad]:-mx-2 [&>*+*]:border-t [&>*+*]:border-foreground/10"
  >
    <slot />
  </div>
</template>
