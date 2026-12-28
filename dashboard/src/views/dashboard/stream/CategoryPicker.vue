<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The category: what it is now, a search that Twitch answers, and the categories of the last streams.
import { refDebounced } from '@vueuse/core';
import { computed, type Ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCategorySearch, type Category } from '@/api/stream';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Spinner } from '@/components/ui/spinner';
import { ensureWords } from '@/i18n';
import Cross from '~icons/nnz/cross';

import { streamWords } from './words';

void ensureWords(streamWords);

// allowFree lets the typed text stand as the category when Twitch finds no match.
// inputId puts an id on the search input, so a label can point at it.
// The search model hands the typed text to a parent that needs it before a result is clicked.
const props = defineProps<{
  channelId: string | null;
  recent: string[];
  allowFree?: boolean;
  clearable?: boolean;
  inputId?: string;
}>();
const { t } = useI18n();
const game = defineModel<string>({ required: true });

const search = defineModel<string>('search', { default: '' });
const asked: Readonly<Ref<string>> = refDebounced(search, 250);
const results = useCategorySearch(() => props.channelId, asked);
const found = computed<Category[]>(() => results.data.value ?? []);
// A search that failed says so with Try again; it never reads as "no category found".
const failed = computed<boolean>(() =>
  results.isError.value && !results.isFetching.value && results.data.value === undefined);
const searching = computed<boolean>(() =>
  asked.value.trim() !== '' && results.data.value === undefined && !failed.value);

const emit = defineEmits<{ picked: [category: Category] }>();

function pick(name: string): void {
  game.value = name;
  search.value = '';
}

function clear(): void {
  game.value = '';
  search.value = '';
}

function pickFound(category: Category): void {
  pick(category.name);
  emit('picked', category);
}
</script>

<template>
  <div class="flex flex-col gap-2">
    <!-- A clearable picker is an optional form field: the search box comes first, so it lines up with the
         field beside it, and the picked game sits under it. -->
    <div
      v-if="game !== ''"
      class="flex items-center gap-1"
      :class="clearable ? 'order-last' : ''"
    >
      <p class="min-w-0 text-sm font-medium">{{ game }}</p>
      <Button
        v-if="clearable"
        type="button"
        variant="ghost"
        size="icon"
        data-category-clear
        :aria-label="t('dashboard.stream.info.categoryClear')"
        @click="clear"
      >
        <Cross class="size-5" aria-hidden="true" />
      </Button>
    </div>
    <Input
      :id="inputId"
      v-model="search"
      data-field="category-search"
      :placeholder="t('dashboard.stream.info.categorySearch')"
    />
    <div
      v-if="asked.trim() !== ''"
      class="flex flex-col rounded-xl border border-border bg-muted p-1"
    >
      <p v-if="searching" role="status" class="flex items-center gap-2 px-3 py-2 text-sm text-muted-foreground">
        <Spinner />
        {{ t('dashboard.stream.info.categorySearching') }}
      </p>
      <InlineNotice
        v-else-if="failed"
        tone="error"
        :error="results.error.value"
        compact
        data-category-error
        class="px-3 py-2"
        @retry="results.refetch()"
      >
        {{ t('dashboard.stream.info.categoryError') }}
      </InlineNotice>
      <p v-else-if="found.length === 0" class="px-3 py-2 text-sm text-muted-foreground">
        {{ t('dashboard.stream.info.categoryNone') }}
      </p>
      <button
        v-if="allowFree && !searching && found.length === 0"
        type="button"
        data-category-free
        class="min-h-9 rounded-lg px-3 py-1.5 text-left text-sm hover:bg-foreground/5"
        @click="pick(asked.trim())"
      >
        {{ t('dashboard.stream.info.categoryUseTyped', { name: asked.trim() }) }}
      </button>
      <button
        v-for="category in found"
        :key="category.id"
        type="button"
        data-category-result
        class="min-h-9 rounded-lg px-3 py-1.5 text-left text-sm hover:bg-foreground/5"
        @click="pickFound(category)"
      >
        {{ category.name }}
      </button>
    </div>
    <div v-if="recent.length > 0" class="flex flex-wrap items-center gap-1.5">
      <span class="text-sm text-muted-foreground">{{
        t('dashboard.stream.info.recentCategories')
      }}</span>
      <Button
        v-for="name in recent"
        :key="name"
        variant="outline"
        size="sm"
        data-recent-category
        @click="pick(name)"
      >
        {{ name }}
      </Button>
    </div>
  </div>
</template>
