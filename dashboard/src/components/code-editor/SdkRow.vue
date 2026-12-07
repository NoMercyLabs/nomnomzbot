<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One row of the SDK reference, for a group or an entry: an icon, a name and one or two lines about it.
import type { Component } from 'vue';

defineProps<{
  icon: Component;
  title: string;
  text: string;
  count?: number;
  // The group of a search result, so a template helper is not taken for a value.
  kind?: string;
}>();
</script>

<template>
  <button
    type="button"
    class="flex w-full items-start gap-2 rounded-md p-2 text-left text-sm outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
  >
    <component :is="icon" class="mt-0.5 size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
    <span class="flex min-w-0 flex-1 flex-col">
      <span v-if="kind" class="text-xs text-muted-foreground" data-sdk-kind>{{ kind }}</span>
      <span class="wrap-anywhere" data-sdk-name>{{ title }}</span>
      <span v-if="text" class="line-clamp-2 text-xs text-muted-foreground">{{ text }}</span>
    </span>
    <span v-if="count !== undefined" class="text-xs text-muted-foreground tabular-nums">{{ count }}</span>
  </button>
</template>
