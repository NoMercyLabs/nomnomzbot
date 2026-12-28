<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { computed, onMounted, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import ChevronDown from '~icons/nnz/chevron-down';

import SearchField from '@/components/layout/SearchField.vue';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarProvider,
} from '@/components/ui/sidebar';
import ChannelSwitch from './ChannelSwitch.vue';
import ProfileMenu from './ProfileMenu.vue';
import SettingsNotFound from './SettingsNotFound.vue';
import SidebarEntries from './SidebarEntries.vue';
import { useNavigation, type VisibleGroup } from './useNavigation';
import { useSettingsSearch } from './useSettingsSearch';

const { t } = useI18n();
const { entries, groups, isCurrent, toggle } = useNavigation();
const { query, available, searching, found } = useSettingsSearch();

const shownGroups = computed<VisibleGroup[]>(() =>
  searching.value
    ? found.value
    : groups.value);

const content = useTemplateRef<InstanceType<typeof SidebarContent>>('content');

const openEntry = computed<string | undefined>(() => entries.value.find(isCurrent)?.route);
// The list changes once the bot has said what the person may read, and that moves the open entry.
const listed = computed<string>(() => entries.value.map((entry) => entry.route).join());

// The list is longer than most screens, so the open page can sit out of view.
function showOpenEntry(): void {
  const list: HTMLElement | undefined = content.value?.$el;

  list?.querySelector('[data-active]')?.scrollIntoView({ block: 'nearest' });
}

onMounted(showOpenEntry);
watch([openEntry, listed], showOpenEntry, { flush: 'post' });
</script>

<template>
  <!-- The sidebar is plain here (collapsible none): the frame shows it from 1024 px only, below that it shows the rail or the bottom bar. -->
  <SidebarProvider class="min-h-0 w-auto">
    <Sidebar collapsible="none" class="h-svh border-r border-sidebar-border">
      <SidebarHeader>
        <ChannelSwitch />
        <SearchField v-if="available" v-model="query" keyless :placeholder="t('frame.nav.findSetting')" />
      </SidebarHeader>
      <SidebarContent ref="content">
        <SettingsNotFound v-if="searching && found.length === 0" :query="query" class="px-4 py-2" />
        <template v-for="group in shownGroups" :key="group.key">
          <Collapsible
            v-if="group.foldable"
            as-child
            :open="group.open"
            @update:open="toggle(group)"
          >
            <SidebarGroup>
              <SidebarGroupLabel as-child>
                <CollapsibleTrigger :disabled="group.holdsOpenPage" class="w-full justify-between">
                  {{ t(`frame.group.${group.key}`) }}
                  <ChevronDown
                    class="size-3.5 transition-transform"
                    :class="group.open ? '' : '-rotate-90'"
                    aria-hidden="true"
                  />
                </CollapsibleTrigger>
              </SidebarGroupLabel>
              <CollapsibleContent>
                <SidebarEntries :entries="group.entries" />
              </CollapsibleContent>
            </SidebarGroup>
          </Collapsible>
          <SidebarGroup v-else>
            <SidebarEntries :entries="group.entries" />
          </SidebarGroup>
        </template>
      </SidebarContent>
      <SidebarFooter>
        <ProfileMenu />
      </SidebarFooter>
    </Sidebar>
  </SidebarProvider>
</template>
