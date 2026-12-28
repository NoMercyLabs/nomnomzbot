<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Overlays page: every overlay of the channel as a list, tabs that filter it, and one overlay beside it.
// The overlay in view is the id in ?id=, so a link opens it; with no id nothing is open, like every other list page.
// Tab counts come from the loaded list: the bot has no count endpoint.
// The audio levels are channel-wide, not one overlay's, so they open from the header in their own drawer.
// The overlay key is channel-wide too: a new one breaks every address at once, so it asks first.
import MenuDotsHorizontal from '~icons/nnz/menu-dots-horizontal';
import Rotate from '~icons/nnz/rotate';
import VolumeTwo from '~icons/nnz/volume-two';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useRotateOverlayKey, useWidgets, type Widget } from '@/api/widgets';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import PanelBeside from '@/components/layout/PanelBeside.vue';
import ReadOnlyScope from '@/components/layout/ReadOnlyScope.vue';
import SidePanel from '@/components/layout/SidePanel.vue';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useFilteredResourceList } from '@/composables/useFilteredResourceList';
import { useScreenFrom } from '@/composables/useLayout';
import { recordSortValue, useRecordSort } from '@/composables/useListSort';
import { errorText } from '@/lib/errors';

import AudioMixPanel from './components/AudioMixPanel.vue';
import NewOverlayDialog from './components/NewOverlayDialog.vue';
import OverlayDetail from './components/OverlayDetail.vue';
import OverlayRow from './components/OverlayRow.vue';
import ThemeColorPanel from './components/ThemeColorPanel.vue';

const FILTERS = {
  all: () => true,
  on: (widget: Widget) => widget.isEnabled,
  off: (widget: Widget) => !widget.isEnabled,
  failed: (widget: Widget) => Boolean(widget.lastRuntimeError),
} as const satisfies Record<string, (widget: Widget) => boolean>;

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const widgets = useWidgets(channelId);
const tablet = useScreenFrom('tablet');
const sort = useRecordSort('overlays', ['updated', 'name', 'lastRun']);
const audioOpen = ref(false);
const creating = ref(false);

const rotateKey = useRotateOverlayKey(channelId);
const keyConfirmOpen = ref(false);
const keyResult = ref<{ tone: 'success' | 'error'; text: string }>();

async function confirmNewKey(): Promise<void> {
  try {
    await rotateKey.mutateAsync();
    keyResult.value = { tone: 'success', text: t('dashboard.overlays.overlayKey.done') };
  } catch (failure) {
    keyResult.value = { tone: 'error', text: errorText(failure, t) };
  }

  keyConfirmOpen.value = false;
}

// An id in the address looks in every overlay, so a switched-off one stays open on the On tab.
const {
  view,
  tabs,
  search,
  visible,
  panelState,
  empty,
  count: shown,
  clearFilters,
  pane,
  asked,
  selectedId,
  selected,
} = useFilteredResourceList({
  query: widgets,
  // Every overlay is listed, the required ones too: this page is where their settings are edited.
  items: () => widgets.data.value && sort.sorted(widgets.data.value, recordSortValue),
  filters: FILTERS,
  tabLabel: (tab) => t(`dashboard.overlays.tabs.${tab}`),
  searchText: (widget) => [widget.name],
  paneKey: 'id',
});

const EMPTY_KEYS = {
  none: 'dashboard.overlays.list.empty',
  filtered: 'dashboard.overlays.list.emptyTab',
} as const;

const emptyText = computed<string>(() =>
  empty.value.kind === 'noMatch'
    ? t('dashboard.overlays.noMatch', { query: empty.value.query })
    : t(EMPTY_KEYS[empty.value.kind]));

const emptyTitle = computed<string>(() =>
  empty.value.kind === 'filtered'
    ? t('dashboard.overlays.list.emptyTabTitle')
    : t('dashboard.overlays.list.emptyTitle'));

const hint = computed<string>(() => t(`dashboard.overlays.hints.${view.value}`));
const count = computed<string | undefined>(() =>
  shown.value === undefined
    ? undefined
    : t('dashboard.overlays.count', { count: shown.value }),
);

function pick(widget: Widget): void {
  pane.open(widget.id);
}

// A new overlay opens at once, so the person can start on its code.
function open(id: string | null): void {
  if (id !== null) {
    pane.open(id);
  }
}
</script>

<template>
  <PageHeader :title="$t('dashboard.overlays.title')">
    <template #actions>
      <!-- A narrow header keeps the title and one More menu; the two secondary actions wait inside it. -->
      <Button
        v-if="can('sounds:read')"
        class="@max-2xl:hidden"
        variant="outline"
        size="sm"
        @click="audioOpen = true"
      >
        <VolumeTwo aria-hidden="true" />
        {{ $t("dashboard.overlays.audioMix.open") }}
      </Button>
      <Button
        v-if="can('widget:write')"
        data-overlay-key
        class="@max-2xl:hidden"
        variant="outline"
        size="sm"
        :loading="rotateKey.isPending.value"
        @click="keyConfirmOpen = true"
      >
        <Rotate aria-hidden="true" />
        {{ $t("dashboard.overlays.overlayKey.button") }}
      </Button>
      <DropdownMenu v-if="can('sounds:read') || can('widget:write')">
        <DropdownMenuTrigger as-child>
          <Button
            data-overlays-more
            class="@2xl:hidden"
            variant="ghost"
            size="icon"
            :aria-label="$t('dashboard.overlays.more')"
          >
            <MenuDotsHorizontal class="size-5" aria-hidden="true" />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end">
          <DropdownMenuItem v-if="can('sounds:read')" data-more-audio @select="audioOpen = true">
            <VolumeTwo aria-hidden="true" />
            {{ $t("dashboard.overlays.audioMix.open") }}
          </DropdownMenuItem>
          <DropdownMenuItem
            v-if="can('widget:write')"
            data-more-overlay-key
            :disabled="rotateKey.isPending.value"
            @select="keyConfirmOpen = true"
          >
            <Rotate aria-hidden="true" />
            {{ $t("dashboard.overlays.overlayKey.button") }}
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
      <PageCreateButton
        :label="$t('dashboard.overlays.new')"
        :disabled-reason="can('widget:write') ? undefined : $t('common.readOnly')"
        @create="creating = true"
      />
    </template>
    <template #bar>
      <!-- Like Commands: the sort leads the bar over the list; on a phone it sits in the list's own head. -->
      <ListSort v-if="tablet && can('widget:read')" v-bind="sort.control.value" />
      <PageTabs v-if="can('widget:read')" :tabs="tabs" />
    </template>
  </PageHeader>
  <InlineNotice
    v-if="keyResult"
    class="mx-6 mt-4 max-md:mx-4"
    data-overlay-key-result
    :tone="keyResult.tone"
    compact
  >
    {{ keyResult.text }}
  </InlineNotice>
  <PanelBeside>
    <ListDetail :show-detail="asked !== ''">
      <template #list>
        <ListPanel
          v-if="can('widget:read')"
          v-model="search"
          class="min-h-80 flex-1"
          :title="$t('dashboard.overlays.list.title')"
          :placeholder="$t('dashboard.overlays.search')"
          :count="count"
          :description="hint"
          :state="panelState"
          :empty-title="emptyTitle"
          :empty-text="emptyText"
          :empty-kind="empty.kind"
          :create-label="$t('dashboard.overlays.list.makeFirst')"
          can-clear-filters
          @clear-filters="clearFilters"
          :error-text="$t('dashboard.overlays.list.error')"
          :error="widgets.error.value"
          :can-create="can('widget:write')"
          @create="creating = true"
          @retry="widgets.refetch()"
        >
          <template v-if="!tablet" #actions>
            <ListSort v-bind="sort.control.value" />
          </template>
          <OverlayRow
            v-for="widget in visible"
            :key="widget.id"
            :widget="widget"
            :selected="widget.id === selectedId"
            @pick="pick(widget)"
          />
        </ListPanel>
      </template>
      <template #detail>
        <DetailEditorPane
          :open="asked !== ''"
          :missing="!selected || !can('widget:read')"
          :idle-title="$t('dashboard.overlays.detail.idleTitle')"
          :idle-text="$t('dashboard.overlays.detail.pick')"
          :missing-text="$t('dashboard.overlays.detail.notFound', { id: asked })"
          :back-label="$t('dashboard.overlays.back')"
          @back="pane.close()"
        >
          <ReadOnlyScope
            v-if="selected && can('widget:read')"
            class="contents"
            :read-only="!can('widget:write')"
            :reason="$t('dashboard.overlays.detail.readOnly')"
          >
            <OverlayDetail :widget="selected" @deleted="pane.close()" @duplicated="open" />
          </ReadOnlyScope>
        </DetailEditorPane>
      </template>
    </ListDetail>
    <template v-if="can('sounds:read')" #panel>
      <SidePanel v-model:open="audioOpen" :label="$t('dashboard.overlays.audioMix.title')">
        <div class="flex min-h-0 flex-col gap-4 overflow-y-auto">
          <AudioMixPanel flush />
          <ThemeColorPanel v-if="can('widget:read')" flush />
        </div>
      </SidePanel>
    </template>
  </PanelBeside>
  <NewOverlayDialog v-model:open="creating" @created="open" />
  <ConfirmDialog
    v-model:open="keyConfirmOpen"
    :title="$t('dashboard.overlays.overlayKey.title')"
    :consequences="[
      $t('dashboard.overlays.overlayKey.stops'),
      $t('dashboard.overlays.overlayKey.recopy'),
    ]"
    :action="$t('dashboard.overlays.overlayKey.action')"
    :pending="rotateKey.isPending.value"
    @confirm="confirmNewKey()"
  />
</template>
