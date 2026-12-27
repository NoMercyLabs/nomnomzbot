<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The picture of a person beside their name, or the first two letters of the name. The name stands next to it, so
// a screen reader skips the picture.
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';

defineProps<{ name: string; imageUrl?: string | null }>();
</script>

<template>
  <Avatar class="size-8" aria-hidden="true">
    <AvatarImage v-if="imageUrl" :src="imageUrl" alt="" />
    <AvatarFallback>{{ name.slice(0, 2).toUpperCase() }}</AvatarFallback>
  </Avatar>
</template>
