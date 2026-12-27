<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One person in a picker: the picture, the name with the platform, and the sign-in name. Two people can share a
// display name, so the sign-in name always shows.
import PersonAvatar from '@/components/layout/PersonAvatar.vue';
import PlatformMark from '@/components/layout/PlatformMark.vue';
import type { PersonChoice } from '@/lib/person';

defineProps<{ person: PersonChoice }>();
</script>

<template>
  <span class="flex min-w-0 items-center gap-2 text-left text-sm">
    <PersonAvatar :name="person.label" :image-url="person.imageUrl" />
    <span class="flex min-w-0 flex-col">
      <span class="flex items-center gap-1.5">
        <span class="min-w-0 wrap-break-word">{{ person.label }}</span>
        <PlatformMark :platform="person.platform" />
      </span>
      <span class="wrap-break-word text-xs text-muted-foreground">{{ person.subLabel }}</span>
    </span>
  </span>
</template>
