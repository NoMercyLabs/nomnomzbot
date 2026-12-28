<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Webhooks: the outbound ones post the channel's events to an outside address; the inbound ones are links an
// outside provider posts to. Both lists follow the bot: a change made anywhere shows without a reload.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageTabs from '@/components/layout/PageTabs.vue';
import { useCan } from '@/composables/useCan';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { useTabbedPage, type TabSpec } from '@/composables/useTabbedPage';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import EgressAllowlistCard from './components/EgressAllowlistCard.vue';
import InboundList from './components/InboundList.vue';
import OutboundList from './components/OutboundList.vue';
import type { InboundSort } from './inboundForm';
import type { OutboundSort } from './outboundForm';

const { t } = useI18n();
const { can } = useCan();

const addingOutbound = ref(false);
const addingInbound = ref(false);

const VIEWS = ['outbound', 'inbound', 'hosts'] as const;

type WebhooksTab = (typeof VIEWS)[number];

const specs = (): readonly TabSpec<WebhooksTab>[] => [
  {
    value: 'outbound',
    label: t('dashboard.settings.webhooks.outbound.tab'),
    action: {
      label: t('dashboard.settings.webhooks.outbound.new'),
      write: 'webhooks:outbound:write',
      run: (): void => {
        addingOutbound.value = true;
      },
    },
  },
  {
    value: 'inbound',
    label: t('dashboard.settings.webhooks.inbound.tab'),
    action: {
      label: t('dashboard.settings.webhooks.inbound.new'),
      write: 'webhooks:inbound:write',
      run: (): void => {
        addingInbound.value = true;
      },
    },
  },
  {
    value: 'hosts',
    label: t('dashboard.settings.webhooks.allowlist.title'),
    read: 'egress:allowlist:read',
  },
];

const { tabs, view, action, canAct } = useTabbedPage(VIEWS, specs);

const tablet = useScreenFrom('tablet');
const outboundSort = useListSortControl<OutboundSort>('outbound-webhooks', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'delivered',
    label: t('dashboard.settings.webhooks.outbound.sortDelivered'),
    newestFirst: true,
  },
]);
const inboundSort = useListSortControl<InboundSort>('inbound-webhooks', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'received',
    label: t('dashboard.settings.webhooks.inbound.sortReceived'),
    newestFirst: true,
  },
]);
</script>

<template>
  <SettingsPageFrame body="none" :crumb="$t('frame.group.settings.developers')">
    <template v-if="canAct && action" #actions>
      <PageCreateButton
        :key="view"
        :data-new-outbound="view === 'outbound' ? '' : undefined"
        :data-new-inbound="view === 'inbound' ? '' : undefined"
        :label="action.label"
        @create="action.run()"
      />
    </template>
    <template #bar>
      <template v-if="tablet">
        <ListSort v-if="view === 'outbound'" v-bind="outboundSort.control.value" />
        <ListSort v-else-if="view === 'inbound'" v-bind="inboundSort.control.value" />
      </template>
      <PageTabs :tabs="tabs" />
    </template>
    <OutboundList
      v-if="view === 'outbound'"
      v-model:adding="addingOutbound"
      :sort="outboundSort"
      :sort-in-head="!tablet"
    />
    <InboundList
      v-else-if="view === 'inbound'"
      v-model:adding="addingInbound"
      :sort="inboundSort"
      :sort-in-head="!tablet"
    />
    <PageBody v-else-if="can('egress:allowlist:read')" column>
      <EgressAllowlistCard />
    </PageBody>
  </SettingsPageFrame>
</template>
