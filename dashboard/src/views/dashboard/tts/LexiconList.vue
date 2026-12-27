<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The pronunciation rules: when a phrase appears in a message, the bot speaks the replacement instead.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useDeleteLexiconEntry, useTtsLexicon, type TtsLexiconEntry } from '@/api/ttsRules';
import ResourceList from '@/components/layout/ResourceList.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { ListSortWithControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

import LexiconAddDialog from './LexiconAddDialog.vue';
import LexiconEditor from './LexiconEditor.vue';
import type { LexiconSort } from './lexiconForm';

const props = defineProps<{ sort: ListSortWithControl<LexiconSort>; sortInHead: boolean }>();
const adding = defineModel<boolean>('adding', { required: true });

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const lexicon = useTtsLexicon(channelId);
const remove = useDeleteLexiconEntry(channelId);
const state = usePanelState(lexicon, (rows) =>
  rows.length === 0);

const search = ref('');
const actionError = ref<string | undefined>(undefined);

// The search looks at the phrase and at what the bot says for it, and both sort as text.
const rows = computed<TtsLexiconEntry[]>(() => {
  const needle = search.value.trim().toLowerCase();
  const matching = (lexicon.data.value ?? []).filter((entry) =>
    `${entry.phrase}\n${entry.replacement}`.toLowerCase().includes(needle));

  return props.sort.sorted(matching, (entry, key) =>
    key === 'name'
      ? entry.phrase
      : entry.replacement);
});

function detailOf(entry: TtsLexiconEntry): string {
  return [entry.replacement, entry.ipa, t(`dashboard.tts.lexicon.kind.${entry.matchKind}`)]
    .filter(Boolean)
    .join(' · ');
}

function removeRule(entry: TtsLexiconEntry, close: () => void): void {
  actionError.value = undefined;
  close();

  remove.mutate(entry.id, {
    onError: (failure: Error): void => {
      actionError.value = errorText(failure, t);
    },
  });
}
</script>

<template>
  <ResourceList
    v-model:search="search"
    words="dashboard.tts.lexicon"
    pane-key="lexicon"
    :rows="rows"
    :state="state"
    :sort="sort"
    :sort-in-head="sortInHead"
    :name-of="(entry) => entry.phrase"
    :detail-of="detailOf"
    :action-error="actionError"
    :can-create="can('tts:config:write')"
    @create="adding = true"
    :error="lexicon.error.value"
    @retry="lexicon.refetch()"
  >
    <template #editor="{ row, close }">
      <LexiconEditor :key="row.id" :entry="row" @remove="removeRule(row, close)" />
    </template>
  </ResourceList>
  <LexiconAddDialog v-model:open="adding" />
</template>
