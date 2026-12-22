<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The plus above a step: it adds the next pick right there. It stays quiet until a pointer or the keyboard
// reaches it, so the steps keep the eye. It is no card ([data-step]), so a drag never counts it.
import Add from '~icons/nnz/add';

import { Button } from '@/components/ui/button';

defineProps<{
  // The number of the step the new one goes before.
  number: string;
}>();

defineEmits<{
  insert: [];
}>();
</script>

<template>
  <li data-insert-point class="-my-2 flex justify-center">
    <Button
      type="button"
      variant="ghost"
      size="icon"
      class="text-muted-foreground opacity-40 hover:opacity-100 focus-visible:opacity-100"
      :aria-label="$t('dashboard.pipelines.workbench.palette.insert', { number })"
      :title="$t('dashboard.pipelines.workbench.palette.insert', { number })"
      @click="$emit('insert')"
    >
      <Add class="size-5" aria-hidden="true" />
    </Button>
  </li>
</template>
