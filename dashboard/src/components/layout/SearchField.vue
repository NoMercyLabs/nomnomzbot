<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The search box of a list. The key "/" focuses it from anywhere on the page, unless
// the person is already typing in a field.
import { useTemplateRef, type HTMLAttributes } from 'vue';

import SearchIcon from '@/components/layout/SearchIcon.vue';
import { InputGroup, InputGroupAddon, InputGroupInput } from '@/components/ui/input-group';
import { Kbd } from '@/components/ui/kbd';
import { useShortcut } from '@/composables/useShortcut';
import { cn } from '@/lib/utils';

// A list search fills its row; only a page that puts it inline (a header bar) passes its own width.
// keyless: a search of the frame leaves "/" to the list on the page.
const props = defineProps<{
  placeholder: string;
  class?: HTMLAttributes['class'];
  keyless?: boolean;
}>();

const query = defineModel<string>({ default: '' });
const input = useTemplateRef<{ $el: HTMLInputElement }>('input');
const shortcut = { key: '/', label: 'common.shortcuts.search' } as const;

function focus(): void {
  input.value?.$el.focus();
}

defineExpose({ focus });

if (!props.keyless) {
  useShortcut(shortcut, focus);
}
</script>

<template>
  <InputGroup data-slot="search-field" :class="cn('@container/search w-full', props.class)">
    <InputGroupAddon>
      <SearchIcon />
    </InputGroupAddon>
    <!-- The browser keeps room for its clear button even when the field is empty, and cuts the
      placeholder with it. -->
    <InputGroupInput
      ref="input"
      v-model="query"
      class="[&:placeholder-shown::-webkit-search-cancel-button]:hidden"
      type="search"
      :placeholder="placeholder"
      :aria-label="placeholder"
      @keydown.escape="input?.$el.blur()"
    />
    <!-- A field under 12rem gives the key cap's room to the placeholder. -->
    <InputGroupAddon v-if="!keyless" align="inline-end" class="@max-[12rem]/search:hidden">
      <!-- A quiet key cap: an outline, not a filled block, curved to the field around it
        (16px minus the 8px inset). The addon rounds key caps itself, so this radius must win. -->
      <Kbd class="rounded-[calc(var(--radius-md)-8px)]! border border-border bg-transparent">
        {{ shortcut.key }}
      </Kbd>
    </InputGroupAddon>
  </InputGroup>
</template>
