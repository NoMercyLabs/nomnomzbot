<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The foot of a capped list panel (the PanelCard footer slot): one ghost button that reveals the next rows.
import { Button } from '@/components/ui/button';

import ChevronDown from '~icons/nnz/chevron-down';

// remaining is absent on a list whose server sends no total. label replaces the words where a list names its rows
// ("Show older messages"). loading: the next rows are on their way, so a second press does nothing.
// PanelCard finds this button by its data-slot and lets the footer stand after the last row.
defineProps<{
  remaining?: number;
  label?: string;
  loading?: boolean;
}>();

defineEmits<{ more: [] }>();
</script>

<template>
  <Button
    data-slot="show-more"
    type="button"
    variant="ghost"
    size="sm"
    class="w-full"
    :loading="loading"
    @click="$emit('more')"
  >
    {{ label ?? (remaining === undefined
      ? $t("common.showMoreUncounted")
      : $t("common.showMore", { count: remaining })) }}
    <ChevronDown aria-hidden="true" />
  </Button>
</template>
