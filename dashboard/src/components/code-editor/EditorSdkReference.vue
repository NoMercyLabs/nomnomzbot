<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The SDK reference: the groups of what the code can use, then the entries of one group, then one entry in full
// with a button that puts it in the code. The search looks in every group at once.
import Lightning from '~icons/nnz/lightning';
import Play from '~icons/nnz/play';
import ChatBot from '~icons/nnz/chat-bot';
import SettingsFader from '~icons/nnz/settings-fader';
import BracketsCurly from '~icons/nnz/brackets-curly';
import Code from '~icons/nnz/code';
import ArrowLeft from '~icons/nnz/arrow-left';

import { computed, ref, watch, type Component } from 'vue';
import { useI18n } from 'vue-i18n';
import SearchIcon from '@/components/layout/SearchIcon.vue';
import { Button } from '@/components/ui/button';
import { InputGroup, InputGroupAddon, InputGroupInput } from '@/components/ui/input-group';
import { byText } from '@/lib/order';
import { buildSdkCatalog, SDK_GROUPS, type SdkEntry, type SdkGroup } from './sdk-catalog';
import SdkEntryDetail from './SdkEntryDetail.vue';
import SdkRow from './SdkRow.vue';
import { searchSdk, useSdkWords, type SdkItem } from './useSdkWords';

const props = defineProps<{ sdkTypes: string }>();

const emit = defineEmits<{ insert: [snippet: string] }>();

const { t } = useI18n();

const ICONS = {
  events: Lightning,
  actions: Play,
  calls: ChatBot,
  settings: SettingsFader,
  helpers: BracketsCurly,
  javascript: Code,
} as const satisfies Record<SdkGroup, Component>;

const search = ref<string>('');
const group = ref<SdkGroup | null>(null);
const openId = ref<string | null>(null);

const entries = computed<SdkEntry[]>(() => buildSdkCatalog(props.sdkTypes));
const items = useSdkWords(entries);
const searching = computed<boolean>(() => search.value.trim() !== '');
const open = computed<SdkItem | undefined>(() =>
  items.value.find((item) => item.id === openId.value));

const groups = computed(() => SDK_GROUPS
  .map((key) => ({ key, count: items.value.filter((item) => item.group === key).length }))
  .filter((one) => one.count > 0));

const shown = computed<SdkItem[]>(() => {
  if (searching.value)
    return searchSdk(items.value, search.value);

  return items.value
    .filter((item) => item.group === group.value)
    .sort(byText((item) => item.title));
});

// Where the back button leads: from an entry to its list, from a list to the groups.
const backLabel = computed<string | null>(() => {
  if (open.value && searching.value)
    return t('codeEditor.sdk.results');

  if (open.value && group.value)
    return t(`codeEditor.sdk.groups.${group.value}.name`);

  return group.value && !searching.value
    ? t('codeEditor.sdk.all')
    : null;
});

function back(): void {
  if (open.value) {
    openId.value = null;
  } else {
    group.value = null;
  }
}

// An event shows its name in code; the others say what they do.
function rowText(item: SdkItem): string {
  return item.group === 'events'
    ? item.name
    : item.doc;
}

watch(search, () => {
  openId.value = null;
});
</script>

<template>
  <div class="flex min-h-0 flex-col gap-2" data-sdk-reference>
    <InputGroup>
      <InputGroupAddon>
        <SearchIcon />
      </InputGroupAddon>
      <InputGroupInput
        v-model="search"
        type="search"
        :placeholder="$t('codeEditor.sdk.search')"
        :aria-label="$t('codeEditor.sdk.search')"
        data-sdk-filter
      />
    </InputGroup>
    <Button
      v-if="backLabel"
      variant="ghost"
      size="sm"
      class="self-start"
      data-sdk-back
      @click="back"
    >
      <ArrowLeft aria-hidden="true" />
      {{ backLabel }}
    </Button>
    <p v-if="items.length === 0" class="px-2 text-sm text-muted-foreground">
      {{ $t('codeEditor.labels.sdkEmpty') }}
    </p>
    <SdkEntryDetail v-else-if="open" :item="open" @insert="emit('insert', $event)" />
    <div v-else-if="group === null && !searching" data-sdk-list>
      <SdkRow
        v-for="one in groups"
        :key="one.key"
        :icon="ICONS[one.key]"
        :title="$t(`codeEditor.sdk.groups.${one.key}.name`)"
        :text="$t(`codeEditor.sdk.groups.${one.key}.text`)"
        :count="one.count"
        :data-sdk-group="one.key"
        @click="group = one.key"
      />
    </div>
    <div v-else data-sdk-list>
      <p v-if="shown.length === 0" class="px-2 text-sm text-muted-foreground">
        {{ $t('codeEditor.labels.sdkNoMatch') }}
      </p>
      <SdkRow
        v-for="item in shown"
        :key="item.id"
        :icon="ICONS[item.group]"
        :title="item.title"
        :text="rowText(item)"
        :kind="searching ? $t(`codeEditor.sdk.groups.${item.group}.one`) : undefined"
        data-sdk-leaf
        @click="openId = item.id"
      />
    </div>
  </div>
</template>
