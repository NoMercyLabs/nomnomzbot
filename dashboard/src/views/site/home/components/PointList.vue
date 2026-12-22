<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A short checked list of things the bot does, read from one message array (a viewer, 2026-12-10: one sentence per
// section felt "very uninformative"). The check mark takes the color of the text around it, so the page accent stays
// on the one main action.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import Check from '~icons/nnz/check';

const props = defineProps<{ messages: string }>();

const { tm, rt } = useI18n();

type Message = Parameters<typeof rt>[0];

const points = computed(() => (tm(props.messages) as Message[]).map((point) => rt(point)));
</script>

<template>
  <ul class="flex flex-col gap-2">
    <li
      v-for="point in points"
      :key="point"
      data-slot="point"
      class="flex items-start gap-2"
    >
      <Check class="mt-[0.2em] size-[1em] flex-none" aria-hidden="true" />
      <!-- Balanced: a point that wraps breaks into even lines, never one or two words alone on the last
           (Stoney, 2026-12-22). -->
      <span class="text-balance">{{ point }}</span>
    </li>
  </ul>
</template>
