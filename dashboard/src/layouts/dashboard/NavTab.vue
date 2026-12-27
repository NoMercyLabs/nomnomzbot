<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One tab of the phone bar and the tablet rail: an icon with its name under it. With a page to go to it is a link,
// without one a button.
import type { Component } from 'vue';
import { RouterLink, type RouteLocationRaw } from 'vue-router';

import { Button, type ButtonVariants } from '@/components/ui/button';

defineProps<{
  icon: Component;
  label: string;
  variant: ButtonVariants['variant'];
  to?: RouteLocationRaw;
}>();
</script>

<template>
  <Button
    :as="to === undefined ? 'button' : RouterLink"
    :to="to"
    :variant="variant"
    class="h-auto! min-h-11 min-w-0 flex-col gap-1! px-0! text-xs [--button-icon:20px]!"
  >
    <component :is="icon" class="size-5" aria-hidden="true" />
    <span class="min-w-0 max-w-full truncate text-center leading-tight tracking-tight">{{ label }}</span>
  </Button>
</template>
