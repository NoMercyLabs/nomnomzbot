<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The text of a setting row: the title with a small hint (the default) at its right end, and the help line below.
// The hint sits on the title line so a long help line never wraps because of it.
// info is help folded into an info icon after the title, for a dense form where a help line per row is too much.
import { useId } from 'vue';

import { FieldInfo } from '@/components/ui/field';
import { useFieldHint } from '@/composables/useTouched';

const props = defineProps<{
  title?: string;
  titleId?: string;
  description?: string;
  hint?: string;
  info?: string;
}>();

const descriptionId = useId();

if (props.description) {
  useFieldHint(descriptionId);
}
</script>

<template>
  <span class="block min-w-0">
    <span v-if="info" class="flex items-center gap-1">
      <span :id="titleId" data-row-title class="min-w-0 text-sm font-medium wrap-break-word">{{
        title
      }}</span>
      <FieldInfo>{{ info }}</FieldInfo>
    </span>
    <span v-else-if="title" :id="titleId" data-row-title class="block text-sm font-medium wrap-break-word">{{
      title
    }}</span>
    <span
      v-if="description"
      :id="descriptionId"
      data-row-description
      class="block max-w-prose text-sm text-balance text-muted-foreground"
    >{{ description }}</span>
    <span v-if="hint" data-row-hint class="block text-xs text-muted-foreground">{{ hint }}</span>
  </span>
</template>
