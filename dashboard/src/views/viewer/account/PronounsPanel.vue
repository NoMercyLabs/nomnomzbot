<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The person's own pronouns. A pick saves at once; the shown value is what the bot holds after the save.
import type { AcceptableValue } from 'reka-ui';
import { computed } from 'vue';

import { useMyPronouns, usePronounCatalog, useSetMyPronouns } from '@/api/viewerAccount';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { usePanelState } from '@/composables/usePanelState';

const none = '0';

const catalog = usePronounCatalog();
const mine = useMyPronouns();
const save = useSetMyPronouns();
// The panel needs both reads: the list to pick from and what the person holds now.
// Without the second one the pickers would claim "nothing picked".
const state = usePanelState({
  data: computed(() =>
    mine.data.value === undefined
      ? undefined
      : catalog.data.value),
  isPending: computed(() => catalog.isPending.value || mine.isPending.value),
  isError: computed(() => catalog.isError.value || mine.isError.value),
});

const primary = computed<string>(() => String(mine.data.value?.pronounId ?? none));
const alt = computed<string>(() => String(mine.data.value?.altPronounId ?? none));

function retry(): void {
  void catalog.refetch();
  void mine.refetch();
}

function pickPrimary(value: AcceptableValue): void {
  save.mutate({ pronounId: Number(value) });
}

function pickAlt(value: AcceptableValue): void {
  save.mutate({ altPronounId: Number(value) });
}
</script>

<template>
  <PanelCard
    :title="$t('viewer.account.pronouns.title')"
    :description="$t('viewer.account.pronouns.description')"
    pad
    :state="state"
    :error-text="$t('viewer.account.pronouns.error')"
    data-viewer-pronouns
    :error="catalog.error.value ?? mine.error.value"
    @retry="retry"
  >
    <div class="grid gap-4 sm:grid-cols-2">
      <Field>
        <FieldLabel for="viewer-pronoun-primary">{{ $t('viewer.account.pronouns.primary') }}</FieldLabel>
        <Select :model-value="primary" @update:model-value="pickPrimary">
          <SelectTrigger id="viewer-pronoun-primary" data-field-primary class="w-full">
            <SelectValue :placeholder="$t('viewer.account.pronouns.pick')" />
          </SelectTrigger>
          <SelectContent>
            <SelectItem :value="none">{{ $t('viewer.account.pronouns.none') }}</SelectItem>
            <SelectItem
              v-for="option in catalog.data.value ?? []"
              :key="option.id"
              :value="String(option.id)"
            >
              {{ option.name }}
            </SelectItem>
          </SelectContent>
        </Select>
      </Field>
      <Field>
        <FieldLabel for="viewer-pronoun-alt">{{ $t('viewer.account.pronouns.alt') }}</FieldLabel>
        <Select :model-value="alt" @update:model-value="pickAlt">
          <SelectTrigger id="viewer-pronoun-alt" data-field-alt class="w-full">
            <SelectValue :placeholder="$t('viewer.account.pronouns.pick')" />
          </SelectTrigger>
          <SelectContent>
            <SelectItem :value="none">{{ $t('viewer.account.pronouns.none') }}</SelectItem>
            <SelectItem
              v-for="option in catalog.data.value ?? []"
              :key="option.id"
              :value="String(option.id)"
            >
              {{ option.name }}
            </SelectItem>
          </SelectContent>
        </Select>
      </Field>
    </div>
  </PanelCard>
</template>
