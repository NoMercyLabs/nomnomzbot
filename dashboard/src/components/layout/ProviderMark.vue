<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The leading mark of a connection row. A provider with a brand logo (PlatformLogo) shows it; every other
// provider shows a designer icon, so the 20px box is never empty and the names in a list start at one edge.
import { computed, type Component } from 'vue';
import ChatBot from '~icons/nnz/chat-bot';

import PlatformLogo from './PlatformLogo.vue';

const props = defineProps<{ provider: string }>();

// Only providers PlatformLogo has no logo for; every other one keeps its brand mark.
const icons: Readonly<Record<string, Component>> = {
  custom_bot: ChatBot,
  kick_bot: ChatBot,
};
const icon = computed(() => icons[props.provider]);
</script>

<template>
  <span data-slot="connection-logo" class="size-5 shrink-0">
    <component :is="icon"
               v-if="icon"
               class="size-5 text-muted-foreground"
               data-slot="provider-icon"
               aria-hidden="true"
    />
    <PlatformLogo v-else :platform="provider" class="size-5" />
  </span>
</template>
