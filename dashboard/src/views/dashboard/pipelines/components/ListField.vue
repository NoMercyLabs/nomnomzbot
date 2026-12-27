<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import type { JsonValue } from '@/lib/json';
// A step setting with many items: one row each, a row is removed on its own, and a new row is empty until it
// is typed in. Empty rows are left out of the saved setting; no rows at all saves without it.
import Add from '~icons/nnz/add';
import ArrowDown from '~icons/nnz/arrow-down';
import ArrowUp from '~icons/nnz/arrow-up';
import Cross from '~icons/nnz/cross';
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue';

import TemplateField from '@/components/layout/TemplateField.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Textarea } from '@/components/ui/textarea';
import { moveItem } from '@/lib/array';

import { itemText, jsonOf, listItem } from './stepFields';

const props = withDefaults(defineProps<{
  id: string;
  value: JsonValue | undefined;
  // A templated setting: each item is a template field, so a brace suggests the helpers and the variables.
  templated?: boolean;
  variables?: string[];
  eventType?: string;
  // The most rows the setting takes; at that count no row is added.
  maxItems?: number;
}>(), {
  templated: false,
  variables: () => [],
  eventType: undefined,
  maxItems: undefined,
});

const emit = defineEmits<{ change: [value: JsonValue[] | undefined] }>();

const root = useTemplateRef<HTMLElement>('root');
const items = ref<string[]>([]);
// What this control just handed over: that one echo keeps the rows not filled in yet; undo and redo reset.
let sent: string | null = null;

watch(() =>
  props.value, (value: JsonValue | undefined) => {
  if (jsonOf(value) !== sent) {
    items.value = toItems(value);
  }

  sent = null;
}, { immediate: true });

function toItems(value: JsonValue | undefined): string[] {
  if (Array.isArray(value))
    return value.map(itemText);

  return value === undefined || value === null || value === ''
    ? []
    : [itemText(value)];
}

// An OBS request or other JSON object gets room for its lines.
function isBlock(text: string): boolean {
  return typeof listItem(text) === 'object' || text.includes('\n');
}

// The rows that hold text, as the setting would save them.
function handedOver(): JsonValue[] | undefined {
  const kept = items.value
    .filter((text) =>
      text.trim() !== '')
    .map(listItem);

  return kept.length === 0
    ? undefined
    : kept;
}

function save(): void {
  const value = handedOver();

  sent = jsonOf(value);
  emit('change', value);
}

function typed(index: number, event: Event): void {
  items.value[index] = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
  save();
}

// A template item changes while it is typed; it is handed over when focus leaves it, so one typed value is
// one undo step.
function written(index: number, text: string): void {
  items.value[index] = text;
}

function leave(event: FocusEvent): void {
  const next = event.relatedTarget;
  const row = event.currentTarget;

  if (next instanceof Node && row instanceof Node && row.contains(next)) return;

  if (jsonOf(props.value) !== jsonOf(handedOver())) {
    save();
  }
}

function remove(index: number): void {
  items.value.splice(index, 1);
  save();
}

function move(index: number, to: number): void {
  items.value = moveItem(items.value, index, to);
  save();
}

const full = computed(() =>
  props.maxItems !== undefined && items.value.length >= props.maxItems);

async function add(): Promise<void> {
  if (full.value) return;

  items.value.push('');
  await nextTick();

  const fields = root.value?.querySelectorAll<HTMLElement>('input, textarea');

  fields?.item(fields.length - 1).focus();
}
</script>

<template>
  <div :id="id" ref="root" data-list-field class="flex flex-col gap-2">
    <!-- list-order: the person's own list; the order they typed is the order the step uses -->
    <div
      v-for="(item, index) in items"
      :key="index"
      data-list-item
      class="flex items-start gap-1"
      @focusout="templated && leave($event)"
    >
      <TemplateField
        v-if="templated"
        class="min-w-0 flex-1"
        :model-value="item"
        context="pipeline"
        :event-type="eventType"
        :label="$t('dashboard.pipelines.workbench.list.item', { number: index + 1 })"
        label-hidden
        :panel="false"
        :rows="isBlock(item) ? 4 : 1"
        :local-names="variables"
        @update:model-value="written(index, $event)"
      />
      <Textarea
        v-else-if="isBlock(item)"
        :model-value="item"
        :aria-label="$t('dashboard.pipelines.workbench.list.item', { number: index + 1 })"
        rows="4"
        class="font-mono text-xs"
        @change="typed(index, $event)"
      />
      <Input
        v-else
        :model-value="item"
        :aria-label="$t('dashboard.pipelines.workbench.list.item', { number: index + 1 })"
        @change="typed(index, $event)"
      />
      <Button
        type="button"
        variant="ghost"
        size="icon"
        data-list-up
        :disabled="index === 0"
        :aria-label="$t('dashboard.pipelines.workbench.list.up', { number: index + 1 })"
        @click="move(index, index - 1)"
      >
        <ArrowUp aria-hidden="true" />
      </Button>
      <Button
        type="button"
        variant="ghost"
        size="icon"
        data-list-down
        :disabled="index === items.length - 1"
        :aria-label="$t('dashboard.pipelines.workbench.list.down', { number: index + 1 })"
        @click="move(index, index + 1)"
      >
        <ArrowDown aria-hidden="true" />
      </Button>
      <Button
        type="button"
        variant="ghost"
        size="icon"
        data-list-remove
        :aria-label="$t('dashboard.pipelines.workbench.list.remove', { number: index + 1 })"
        @click="remove(index)"
      >
        <Cross aria-hidden="true" />
      </Button>
    </div>
    <Button type="button"
            variant="outline"
            size="sm"
            data-list-add
            class="self-start"
            :disabled-reason="full ? $t('common.off.listFull') : undefined"
            @click="add"
    >
      <Add aria-hidden="true" />
      {{ $t('dashboard.pipelines.workbench.list.add') }}
    </Button>
  </div>
</template>
