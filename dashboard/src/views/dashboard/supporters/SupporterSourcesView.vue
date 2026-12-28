<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Where a channel's tips and memberships come from: one list of every service with its state. The setup
// details (address, secret, account) live in the service's own dialog, so the list carries no form and no
// row shouts: Set up and Manage are outline buttons, and Save in the dialog is the one primary action.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  isBrokenSource,
  supporterSources,
  useDeleteSupporterConnection,
  useSupporterConnections,
  type SupporterConnection,
  type SupporterSourceKey,
} from '@/api/supporters';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ConnectionRow, { type ConnectionState } from '@/components/layout/ConnectionRow.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';

import SupporterSourceDialog from './SupporterSourceDialog.vue';

type SourceState = 'broken' | 'connected' | 'paused' | 'none';

const rowStates = {
  broken: 'attention',
  connected: 'connected',
  paused: 'disconnected',
  none: 'disconnected',
} as const satisfies Record<SourceState, ConnectionState>;

const { t } = useI18n();
const time = useTime();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const connections = useSupporterConnections(channelId);

const editing = ref<SupporterSourceKey | null>(null);
const remove = useDeleteSupporterConnection(channelId);
const removing = ref<SupporterSourceKey | null>(null);
const removeOpen = computed<boolean>({
  get: () => removing.value !== null,
  set: (value: boolean) => {
    if (!value) {
      removing.value = null;
    }
  },
});

function confirmRemove(): void {
  if (removing.value === null) return;

  remove.mutate(removing.value, {
    onSettled: (): void => {
      removing.value = null;
    },
  });
}

const state = usePanelState(connections, () => false);
const canEdit = computed<boolean>(() => can('supporters:config:write'));

function stateOf(stored: SupporterConnection | undefined): SourceState {
  if (stored === undefined)
    return 'none';

  if (!stored.isEnabled)
    return 'paused';

  return isBrokenSource(stored)
    ? 'broken'
    : 'connected';
}

type SourceSort = 'name' | 'status';

// A source that needs a person comes first, then the ones in use, when a person sorts by status.
const sort = useListSortControl<SourceSort>('supporter-sources', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'status', label: t('listSort.keys.status') },
]);

const stateRank = {
  broken: 0,
  connected: 1,
  paused: 2,
  none: 3,
} as const satisfies Record<SourceState, number>;

const rows = computed(() =>
  sort.sorted(
    (Object.keys(supporterSources) as SupporterSourceKey[]).map((key) => ({
      key,
      name: t(`dashboard.supporters.connections.sources.${key}`),
      stored: connections.data.value?.find((entry: SupporterConnection) => entry.sourceKey === key),
    })),
    (row, key) => {
      switch (key) {
        case 'status':
          return stateRank[stateOf(row.stored)];
        case 'name':
          return row.name;
      }
    },
  ),
);

function detailOf(key: SupporterSourceKey, stored: SupporterConnection | undefined): string {
  if (stateOf(stored) === 'broken')
    return t('dashboard.supporters.sources.brokenHint');

  if (stored?.lastEventAt)
    return t('dashboard.supporters.sources.lastEvent', { time: time.dateTime(stored.lastEventAt) });

  return stored === undefined
    ? t(`dashboard.supporters.connections.mode.${supporterSources[key].mode}`)
    : t('dashboard.supporters.sources.noEvents');
}
</script>

<template>
  <PageHeader :title="t('dashboard.supporters.sources.title')" :crumb="t('frame.group.settings.connections')" />
  <PageBody>
    <PanelCard
      tier="lead"
      :title="t('dashboard.supporters.sources.listTitle')"
      :description="t('dashboard.supporters.sources.listNote')"
      :state="state"
      :error-text="t('dashboard.supporters.sources.error')"
      :error="connections.error.value"
      @retry="connections.refetch()"
    >
      <template #actions>
        <ListSort v-bind="sort.control.value" :row-count="rows.length" />
      </template>
      <RowGroup>
        <ConnectionRow
          v-for="row in rows"
          :key="row.key"
          :data-source="row.key"
          :provider="row.key"
          :name="row.name"
          :state="rowStates[stateOf(row.stored)]"
          :label="t(`dashboard.supporters.sources.state.${stateOf(row.stored)}`)"
          :detail="detailOf(row.key, row.stored)"
        >
          <template v-if="canEdit" #actions>
            <Button
              variant="outline"
              size="sm"
              :data-source-action="row.key"
              @click="editing = row.key"
            >
              {{
                row.stored === undefined
                  ? t("dashboard.supporters.sources.setUp")
                  : t("dashboard.supporters.sources.manage")
              }}
            </Button>
            <Button
              v-if="row.stored !== undefined"
              variant="outline"
              size="sm"
              class="hover:text-destructive focus-visible:text-destructive"
              :data-source-remove="row.key"
              @click="removing = row.key"
            >
              {{ t("dashboard.supporters.sources.remove") }}
            </Button>
          </template>
        </ConnectionRow>
      </RowGroup>
    </PanelCard>
    <SupporterSourceDialog v-if="canEdit" v-model:source="editing" />
    <ConfirmDialog
      v-model:open="removeOpen"
      :title="t('dashboard.supporters.sources.removeTitle', { name: removing ? t(`dashboard.supporters.connections.sources.${removing}`) : '' })"
      :description="t('dashboard.supporters.sources.removeDescription')"
      :action="t('dashboard.supporters.sources.removeAction')"
      :pending="remove.isPending.value"
      @confirm="confirmRemove"
    />
  </PageBody>
</template>
