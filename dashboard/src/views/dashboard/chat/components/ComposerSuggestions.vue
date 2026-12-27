<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The list above the send box while a word is being completed. It floats over the feed, so the chat stays where it is
// (Stoney 2026-12-27: "the whole chat is pushed away when opening this"). A press keeps the cursor in the box.
import { watch } from 'vue';

import LiveChannelRow from '@/components/layout/LiveChannelRow.vue';

import type { Suggestion } from '../composerSuggest';

const props = defineProps<{
  listId: string;
  suggestions: readonly Suggestion[];
  active: number;
}>();

const emit = defineEmits<{ pick: [suggestion: Suggestion] }>();

// The chosen row stays in sight, also when the arrows go past the end of a long list.
watch(() => props.suggestions[props.active]?.insert, () => {
  document.getElementById(`${props.listId}-${props.active}`)?.scrollIntoView({ block: 'nearest' });
}, { flush: 'post' });
</script>

<template>
  <!-- The height cuts a long list through a row, so it is clear that it scrolls. -->
  <ul
    :id="listId"
    data-suggestions
    role="listbox"
    :aria-label="$t('dashboard.chat.composer.suggestions')"
    class="absolute inset-s-0 bottom-full z-20 mb-2 w-full sm:w-80 max-h-[min(--spacing(77),40dvh)] overflow-y-auto rounded-md border border-input bg-popover p-1 text-popover-foreground shadow-md"
  >
    <!-- Keyed by place: two providers may hold the same emote code, and equal keys leave old rows behind. -->
    <li
      v-for="(suggestion, at) in suggestions"
      :id="`${listId}-${at}`"
      :key="at"
      :data-suggestion="suggestion.insert"
      role="option"
      :aria-selected="at === active"
      class="flex cursor-pointer items-center gap-2 rounded-[calc(var(--radius-md)-4px)] px-2 py-1.5 text-sm"
      :class="{ 'bg-foreground/15': at === active }"
      @mousedown.prevent
      @click="emit('pick', suggestion)"
    >
      <LiveChannelRow
        v-if="suggestion.kind === 'channel'"
        :name="suggestion.label"
        :image="suggestion.image"
        :game="suggestion.hint || null"
        :viewers="suggestion.viewers ?? null"
      />
      <img
        v-else-if="suggestion.image"
        :src="suggestion.image"
        alt=""
        class="size-6 flex-none object-contain"
      />
      <span v-else-if="suggestion.kind === 'emoji'" class="flex size-6 flex-none items-center justify-center text-lg" aria-hidden="true">{{ suggestion.insert }}</span>
      <!-- A command row is the name in full, then its arguments. A command or chatter list is all one kind, so no kind word. -->
      <template v-if="suggestion.kind === 'command'">
        <span class="flex-none">{{ suggestion.label }}</span>
        <span class="min-w-0 flex-1 truncate text-end text-xs text-muted-foreground">{{ suggestion.hint }}</span>
      </template>
      <template v-else-if="suggestion.kind !== 'channel'">
        <span class="min-w-0 flex-1 truncate">{{ suggestion.label }}</span>
        <span v-if="suggestion.hint" class="min-w-0 truncate text-xs text-muted-foreground">{{ suggestion.hint }}</span>
      </template>
      <span v-if="suggestion.kind === 'emote' || suggestion.kind === 'emoji'" data-suggestion-kind class="flex-none text-xs text-muted-foreground">{{
        suggestion.provider
          ? $t(`asset.providers.${suggestion.provider}`)
          : $t(`dashboard.chat.composer.kind.${suggestion.kind}`)
      }}</span>
    </li>
  </ul>
</template>
