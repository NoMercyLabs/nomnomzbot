<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The VTube Studio page: link it, then load models, fire hotkeys and set expressions.
// Dots: green linked, orange needs the approval, red failed, gray off.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useVtsConnection, useVtsInventory } from '@/api/vts';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';
import { usePanelState } from '@/composables/usePanelState';

import VtsConnectionPanel from './components/VtsConnectionPanel.vue';
import VtsExpressionsPanel from './components/VtsExpressionsPanel.vue';
import VtsHotkeysPanel from './components/VtsHotkeysPanel.vue';
import { vtsHealth, vtsReady } from './vtsHealth';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const VIEWS = ['connection', 'hotkeys', 'expressions'] as const;

type VtsTab = (typeof VIEWS)[number];

// The whole page needs the VTS config read key, so every tab carries it.
const specs = (): readonly TabSpec<VtsTab>[] =>
  VIEWS.map((value) => ({
    value,
    label: t(`dashboard.vts.tabs.${value}`),
    read: 'vts:config:read',
  }));
const { tabs, view } = useTabbedPage(VIEWS, specs);

const connection = useVtsConnection(channelId);
const ready = computed<boolean>(() => vtsReady(connection.data.value));
const inventory = useVtsInventory(channelId, ready);

const connectionPanel = usePanelState(connection);
const inventoryPanel = usePanelState(inventory);
const health = computed(() => vtsHealth(connection.data.value));

function retry(): void {
  void connection.refetch();
  void inventory.refetch();
}
</script>

<template>
  <PageHeader :title="$t('dashboard.vts.title')">
    <template #status>
      <span
        v-if="can('vts:config:read')"
        data-vts-overall
        class="inline-flex min-w-0 flex-1 items-center gap-2 text-sm text-muted-foreground"
      >
        <span class="dot flex-none" :class="health.dot" aria-hidden="true" />
        <span data-vts-overall-text class="min-w-0 truncate">{{ $t(`dashboard.vts.status.${health.reason}`) }}</span>
      </span>
    </template>
    <template #bar><PageTabs v-if="can('vts:config:read')" :tabs="tabs" /></template>
  </PageHeader>
  <PageBody>
    <div v-if="can('vts:config:read')" data-page-inset class="grid gap-4 @container">
      <VtsHotkeysPanel
        v-if="view === 'hotkeys'"
        :inventory="inventory.data.value"
        :panel-state="inventoryPanel"
        :error="inventory.error.value"
        :offline="!ready"
        @retry="retry"
      />
      <VtsExpressionsPanel
        v-else-if="view === 'expressions'"
        :inventory="inventory.data.value"
        :panel-state="inventoryPanel"
        :error="inventory.error.value"
        :offline="!ready"
        @retry="retry"
      />
      <VtsConnectionPanel
        v-else
        :connection="connection.data.value"
        :panel-state="connectionPanel"
        :error="connection.error.value"
        @retry="retry"
      />
    </div>
  </PageBody>
</template>
