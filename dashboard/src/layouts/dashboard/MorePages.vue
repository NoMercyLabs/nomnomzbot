<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The More tab of the phone bar and the tablet rail: the pages the bar has no room for open in a drawer, one
// full-width row each, as the "More" tab of a phone app does.
import { computed, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronRight from '~icons/nnz/chevron-right';
import Cross from '~icons/nnz/cross';
import MenuDotsHorizontal from '~icons/nnz/menu-dots-horizontal';

import SearchField from '@/components/layout/SearchField.vue';
import { Button } from '@/components/ui/button';
import {
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
} from '@/components/ui/drawer';
import { Item, ItemActions, ItemContent, ItemGroup, ItemMedia, ItemTitle } from '@/components/ui/item';
import type { NavEntry } from './navigation';
import NavTab from './NavTab.vue';
import SettingsNotFound from './SettingsNotFound.vue';
import { useNavigation, type VisibleGroup } from './useNavigation';
import { useSettingsSearch } from './useSettingsSearch';

defineOptions({ inheritAttrs: false });

const props = defineProps<{
  entries: readonly NavEntry[];
  // The edge the drawer comes from and swipes back to: the edge its bar sits on.
  edge: 'down' | 'left';
}>();

const { t } = useI18n();
const { groups, isCurrent, linkTo } = useNavigation();
const { query, available, searching, found } = useSettingsSearch();
const open = ref(false);
const list = useTemplateRef<HTMLElement>('list');

// By route: each useNavigation builds its own entry objects.
const routes = computed(() => new Set(props.entries.map((entry) => entry.route)));

// The drawer keeps the sidebar's groups, so 23 pages read as a few named lists. A group the bar emptied has no heading.
const drawerGroups = computed<VisibleGroup[]>(() =>
  groups.value
    .map((group) => ({
      ...group,
      entries: group.entries.filter((entry) => routes.value.has(entry.route)),
    }))
    .filter((group) => group.entries.length > 0),
);

// A search looks through every settings page, also the ones the bar already shows.
const shownGroups = computed<VisibleGroup[]>(() =>
  searching.value
    ? found.value
    : drawerGroups.value);

// Each visit to the drawer starts with the whole list.
watch(open, (opened) => {
  if (opened) {
    query.value = '';
  }
});

// The list is longer than a phone, so the open page can sit out of view.
function showOpenPage(): void {
  list.value?.querySelector('[aria-current="page"]')?.scrollIntoView({ block: 'center' });
}
</script>

<template>
  <Drawer v-model:open="open" :swipe-direction="edge">
    <DrawerTrigger as-child>
      <NavTab
        v-bind="$attrs"
        :icon="MenuDotsHorizontal"
        :label="t('frame.nav.more')"
        variant="ghost"
      />
    </DrawerTrigger>
    <DrawerContent data-slot="more-drawer" @open-auto-focus="showOpenPage">
      <DrawerHeader class="flex-row items-center justify-between">
        <DrawerTitle>{{ t('frame.nav.more') }}</DrawerTitle>
        <DrawerDescription class="sr-only">{{ t('frame.nav.moreHelp') }}</DrawerDescription>
        <Button
          data-drawer-close
          variant="ghost"
          size="icon"
          :aria-label="t('common.close')"
          @click="open = false"
        >
          <Cross class="size-5" aria-hidden="true" />
        </Button>
      </DrawerHeader>
      <div v-if="available" class="flex-none px-4 pb-2">
        <SearchField v-model="query" keyless :placeholder="t('frame.nav.findSetting')" />
      </div>
      <div ref="list" class="overflow-y-auto px-2 pb-4">
        <SettingsNotFound v-if="searching && found.length === 0" :query="query" class="px-2 py-2" />
        <ItemGroup v-for="group in shownGroups" :key="group.key" data-slot="more-group" class="pb-2">
          <p
            v-if="group.foldable"
            data-slot="more-group-label"
            class="px-2 pt-2 pb-1 text-xs font-medium text-muted-foreground"
          >{{ t(`frame.group.${group.key}`) }}</p>
          <Item
            v-for="entry in group.entries"
            :key="entry.route"
            size="sm"
            :class="isCurrent(entry) && 'bg-muted'"
            as-child
          >
            <RouterLink
              :to="linkTo(entry)"
              :aria-current="isCurrent(entry) ? 'page' : undefined"
              @click="open = false"
            >
              <ItemMedia variant="icon">
                <component :is="entry.icon" aria-hidden="true" />
              </ItemMedia>
              <ItemContent>
                <ItemTitle>{{ t(`frame.nav.${entry.label}`) }}</ItemTitle>
              </ItemContent>
              <ItemActions>
                <ChevronRight class="size-4 text-muted-foreground" aria-hidden="true" />
              </ItemActions>
            </RouterLink>
          </Item>
        </ItemGroup>
      </div>
    </DrawerContent>
  </Drawer>
</template>
