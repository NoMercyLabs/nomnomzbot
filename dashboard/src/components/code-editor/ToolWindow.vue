<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One tool window of the editor: a slim header with its name, its own actions and a hide button, then its body,
// which scrolls on its own. It sits flush against the editor, parted by a one-pixel divider, as in WebStorm.
import Cross from '~icons/nnz/cross';
import { Button } from '@/components/ui/button';

defineProps<{
  title: string;
}>();

const emit = defineEmits<{
  hide: [];
}>();
</script>

<template>
  <section
    class="flex min-h-0 min-w-0 flex-col gap-1 overflow-hidden rounded-xl border bg-card p-2"
    :aria-label="title"
  >
    <header class="flex h-8 shrink-0 items-center gap-1 pl-2">
      <h2 class="min-w-0 flex-1 truncate text-xs font-medium text-muted-foreground">{{ title }}</h2>
      <slot name="actions" />
      <Button
        variant="ghost"
        size="icon-xs"
        :aria-label="$t('codeEditor.labels.hideToolWindow', { name: title })"
        data-tool-hide
        @click="emit('hide')"
      >
        <Cross aria-hidden="true" />
      </Button>
    </header>
    <div class="min-h-0 flex-1 overflow-y-auto">
      <slot />
    </div>
  </section>
</template>
