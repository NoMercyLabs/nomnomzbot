<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Permissions: the team and its roles, the lowest role for each action, and the dangerous capabilities given to one person.
// Each is its own tab, and the bot's long list of actions is split by area, so the page never runs on for miles.
// The tab (?view=) and the area (?area=) sit in the address, so a link or the Back button lands on the same place.
// What the caller may change follows the bot's own gates (roles:manage; permit:issue for a person's capabilities); a reader sees the page without the controls.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useChannelAccess } from '@/api/access';
import { useActionMatrix, useMembers, usePersonGrants } from '@/api/permissions';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePageView } from '@/composables/usePageView';
import { useQueryPane } from '@/composables/useQueryPane';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import {
  actionAreaSortValue,
  groupByArea,
  matchesSearch,
  useActionAbout,
  useActionName,
  useAreaLabel,
  type ActionAreaSort,
} from './actionArea';
import ActionAreaList from './components/ActionAreaList.vue';
import ActionMatrixPanel from './components/ActionMatrixPanel.vue';
import PersonGrantsPanel from './components/PersonGrantsPanel.vue';
import TeamRolesPanel from './components/TeamRolesPanel.vue';
import { capabilityGrants } from './personGrant';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const access = useChannelAccess(channelId);
const members = useMembers(channelId);
const matrix = useActionMatrix(channelId);
const grants = usePersonGrants(channelId);
const labelOf = useAreaLabel();
const nameOf = useActionName();
const aboutOf = useActionAbout();

const VIEWS = ['team', 'actions', 'capabilities'] as const;

type PermissionsTab = (typeof VIEWS)[number];

const counts = computed(() =>
  ({
    team: members.data.value?.length,
    actions: matrix.data.value?.length,
    capabilities: grants.data.value && capabilityGrants(grants.data.value).length,
  }) as const satisfies Record<PermissionsTab, number | undefined>);

const specs = (): readonly TabSpec<PermissionsTab>[] =>
  VIEWS.map((value) => ({
    value,
    label: t(`dashboard.settings.permissions.tabs.${value}`),
    count: counts.value[value],
  }));
const { tabs, view } = useTabbedPage(VIEWS, specs);

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<ActionAreaSort>('action-areas', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'actions',
    label: t('dashboard.settings.permissions.areas.sortActions'),
    newestFirst: true,
  },
  {
    value: 'changed',
    label: t('dashboard.settings.permissions.areas.sortChanged'),
    newestFirst: true,
  },
]);

const search = ref('');
const found = computed(() =>
  (matrix.data.value ?? []).filter((row) =>
    matchesSearch(row, search.value, nameOf, aboutOf)));
const areas = computed(() =>
  sort.sorted(groupByArea(found.value, labelOf), actionAreaSortValue));
const area = usePageView(
  () =>
    areas.value.map((group) => group.area),
  'area',
);

// On a phone the list and the area take turns: an area in the address opens it over the list.
const pane = useQueryPane('area');
const areaOpen = computed<boolean>(() => pane.id.value !== null);
</script>

<template>
  <SettingsPageFrame :body="view === 'actions' ? 'none' : undefined">
    <template #bar>
      <ListSort v-if="tablet && view === 'actions'" v-bind="sort.control.value" />
      <PageTabs :tabs="tabs" />
    </template>

    <ListDetail v-if="view === 'actions'" data-view="permissions" :show-detail="areaOpen">
      <template #list>
        <ActionAreaList
          v-model:search="search"
          :areas="areas"
          :selected="areaOpen ? area : undefined"
          :sort="sort"
          :sort-in-head="!tablet"
          @pick="pane.open"
        />
      </template>
      <template v-if="area" #detail>
        <DetailEditorPane
          :open="Boolean(area)"
          :idle-title="$t('dashboard.settings.permissions.areas.pickTitle')"
          :idle-text="$t('dashboard.settings.permissions.areas.pick')"
          :back-label="$t('dashboard.settings.permissions.areas.back')"
          @back="pane.close"
        >
          <ActionMatrixPanel
            :can-manage="access.can('roles:manage')"
            :area="area"
            :search="search"
            @clear-search="search = ''"
          />
        </DetailEditorPane>
      </template>
    </ListDetail>

    <div v-else data-view="permissions" class="flex flex-col gap-4">
      <PersonGrantsPanel v-if="view === 'capabilities'" :can-manage="access.can('permit:issue')" />
      <TeamRolesPanel v-else :can-manage="access.can('roles:manage')" />
    </div>
  </SettingsPageFrame>
</template>
