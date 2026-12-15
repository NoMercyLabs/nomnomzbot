<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The categories a timer is limited to. Each one is picked from the Twitch category search, never typed;
// an empty list means every category.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import type { Category } from '@/api/stream';
import type { TimerCategory } from '@/api/timers';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { useCan } from '@/composables/useCan';
import CategoryPicker from '@/views/dashboard/stream/CategoryPicker.vue';
import Cross from '~icons/nnz/cross';

import { withCategory, withoutCategory } from './timerDraft';

defineProps<{ channelId: string | null }>();

const categories = defineModel<readonly TimerCategory[]>({ required: true });
const { t } = useI18n();
const { can } = useCan();

// The picker shows the name it was last given; a picked category goes to the list and clears it.
const shown = ref('');

function pick(category: Category): void {
  categories.value = withCategory(categories.value, category);
  shown.value = '';
}
</script>

<template>
  <Field data-timer-categories>
    <div class="flex items-center gap-1.5">
      <FieldLabel>{{ t("dashboard.timers.editor.categories") }}</FieldLabel>
      <FieldInfo>{{ t("dashboard.timers.editor.categoriesHelp") }}</FieldInfo>
    </div>
    <p v-if="categories.length === 0" class="text-sm text-muted-foreground">
      {{ t("dashboard.timers.editor.categoriesEmpty") }}
    </p>
    <ul v-else class="flex flex-col gap-1">
      <li
        v-for="category in categories"
        :key="`${category.platform}:${category.categoryId}`"
        data-timer-category
        class="flex items-center justify-between gap-2 rounded-lg border border-border bg-muted py-0.5 pl-3 pr-0.5"
      >
        <span class="min-w-0 truncate text-sm font-medium">{{ category.name }}</span>
        <Button
          v-if="can('timers:write')"
          variant="ghost"
          size="icon"
          :aria-label="t('dashboard.timers.editor.categoryRemove', { name: category.name })"
          @click="categories = withoutCategory(categories, category)"
        >
          <Cross class="size-5" />
        </Button>
      </li>
    </ul>
    <CategoryPicker
      v-if="can('timers:write')"
      v-model="shown"
      :channel-id="channelId"
      :recent="[]"
      @picked="pick"
    />
  </Field>
</template>
