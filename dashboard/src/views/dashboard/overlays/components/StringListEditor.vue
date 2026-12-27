<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A list of texts edited row by row: type in a row, move it up or down, remove it, or add a row at the end.
// A removed row can be put back from its toast.
import { onBeforeUnmount } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';
import Add from '~icons/nnz/add';
import ArrowDown from '~icons/nnz/arrow-down';
import ArrowUp from '~icons/nnz/arrow-up';
import Trash from '~icons/nnz/trash';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { toastWithUndo } from '@/composables/useActionToast';
import { ensureWords } from '@/i18n';
import { moveItem } from '@/lib/array';

import { overlayWords } from '../words';

void ensureWords(overlayWords);

const props = defineProps<{ items: string[] }>();
const emit = defineEmits<{ update: [items: string[]] }>();

function edit(index: number, value: string): void {
  emit('update', props.items.map((item, at) =>
    at === index
      ? value
      : item));
}

const { t } = useI18n();
// The Undo toasts of this list. They go with the list, so an Undo never outlives its list.
const offered: (string | number)[] = [];

function putBack(removed: string[], index: number): void {
  const next = props.items.slice();

  next.splice(index, 0, ...removed);
  emit('update', next);
}

function remove(index: number): void {
  const removed = props.items.slice(index, index + 1);

  emit('update', props.items.filter((_, at) => at !== index));

  const said = t('dashboard.overlays.detail.settings.list.removed');
  const id = toastWithUndo(said, () =>
    putBack(removed, index));

  offered.push(id);
}

onBeforeUnmount(() => {
  offered.forEach((id) => toast.dismiss(id));
});

function move(index: number, to: number): void {
  emit('update', moveItem(props.items, index, to));
}

function add(): void {
  emit('update', [...props.items, '']);
}
</script>

<template>
  <div class="flex w-full flex-col gap-2">
    <p v-if="items.length === 0" class="text-sm text-muted-foreground">
      {{ $t('dashboard.overlays.detail.settings.list.empty') }}
    </p>

    <!-- list-order: the person orders these items with the move buttons -->
    <div v-for="(item, index) in items" :key="index" data-list-item class="flex items-center gap-1">
      <Input
        class="min-w-0 flex-1"
        :model-value="item"
        :aria-label="$t('dashboard.overlays.detail.settings.list.item', { number: index + 1 })"
        @update:model-value="edit(index, String($event))"
      />
      <Button
        data-list-up
        variant="ghost"
        size="icon"
        :disabled="index === 0"
        :aria-label="$t('dashboard.overlays.detail.settings.list.up', { number: index + 1 })"
        @click="move(index, index - 1)"
      >
        <ArrowUp class="size-5" aria-hidden="true" />
      </Button>
      <Button
        data-list-down
        variant="ghost"
        size="icon"
        :disabled="index === items.length - 1"
        :aria-label="$t('dashboard.overlays.detail.settings.list.down', { number: index + 1 })"
        @click="move(index, index + 1)"
      >
        <ArrowDown class="size-5" aria-hidden="true" />
      </Button>
      <Button
        data-list-remove
        variant="ghost"
        size="icon"
        :aria-label="$t('dashboard.overlays.detail.settings.list.remove', { number: index + 1 })"
        @click="remove(index)"
      >
        <Trash class="size-5" aria-hidden="true" />
      </Button>
    </div>

    <Button data-list-add variant="outline" class="self-start" @click="add">
      <Add class="size-5" aria-hidden="true" />
      {{ $t('dashboard.overlays.detail.settings.list.add') }}
    </Button>
  </div>
</template>
