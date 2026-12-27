<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Chat triggers tab: the channel's keyword triggers on the left, the open trigger on the right.
// The open trigger lives in the address (?trigger=), so a refresh or a link keeps it.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useChatTriggers,
  useDeleteChatTrigger,
  useUpdateChatTrigger,
  type ChatTrigger,
} from '@/api/chatTriggers';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Switch } from '@/components/ui/switch';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { recordSortValue, type ListSortWithControl, type RecordSortKey } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { errorText } from '@/lib/errors';

import ChatTriggerEditor from './ChatTriggerEditor.vue';
import NewChatTriggerDialog from './NewChatTriggerDialog.vue';

const props = defineProps<{
  sort: ListSortWithControl<RecordSortKey>;
  // On a phone the page has no bar, so the sort sits in this list's head.
  sortInHead: boolean;
}>();
const creating = defineModel<boolean>('creating', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const triggers = useChatTriggers(channelId);
const update = useUpdateChatTrigger(channelId);
const remove = useDeleteChatTrigger(channelId);

const panel = usePanelState(triggers, (data: ChatTrigger[]): boolean =>
  data.length === 0);

const search = ref('');

// A trigger is named by the words it listens for.
const rows = computed<ChatTrigger[]>(() => {
  const needle = search.value.trim().toLowerCase();
  const found = (triggers.data.value ?? []).filter((item): boolean =>
    item.pattern.toLowerCase().includes(needle));

  return props.sort.sorted(found, (item, key) =>
    recordSortValue({ ...item, name: item.pattern }, key));
});

const pane = useQueryPane('trigger');
const selected = pane.id;
const row = computed<ChatTrigger | undefined>(() =>
  (triggers.data.value ?? []).find((item): boolean => item.id === selected.value),
);

// Why the last switch or delete was refused; the next one clears it.
const refused = computed<Error | null>(() => update.error.value ?? remove.error.value);

function toggle(item: ChatTrigger): void {
  remove.reset();
  update.mutate({ triggerId: item.id, change: { isEnabled: !item.isEnabled } });
}

function removeTrigger(item: ChatTrigger): void {
  pane.close();
  update.reset();
  remove.mutate(item.id);
}
</script>

<template>
  <ListDetail :show-detail="row !== undefined">
    <template #list>
      <InlineNotice v-if="refused"
                    class="mb-3"
                    tone="error"
                    compact
                    data-action-error
      >
        {{ errorText(refused, t) }}
      </InlineNotice>
      <ListPanel
        v-model="search"
        :title="$t('dashboard.timers.triggers.list.title')"
        :placeholder="$t('dashboard.timers.triggers.list.search')"
        :count="$t('dashboard.timers.triggers.list.count', { count: rows.length })"
        :state="panel"
        :error-text="$t('dashboard.timers.triggers.list.error')"
        :error="triggers.error.value"
        @retry="triggers.refetch()"
      >
        <template v-if="sortInHead" #actions>
          <ListSort v-bind="sort.control.value" />
        </template>
        <template #empty>
          <EmptyState kind="none" :description="$t('dashboard.timers.triggers.list.empty')">
            <template v-if="can('chattriggers:write')" #action>
              <Button type="button" size="sm" variant="outline" @click="creating = true">{{
                $t('dashboard.timers.triggers.list.makeFirst')
              }}</Button>
            </template>
          </EmptyState>
        </template>
        <EmptyState
          v-if="rows.length === 0"
          kind="noMatch"
          :description="$t('dashboard.timers.triggers.list.noMatch')"
        />
        <SummaryRow
          v-for="item in rows"
          v-else
          :key="item.id"
          pick
          clamp
          :selected="item.id === selected"
          :title="item.pattern"
          :detail="$t(`dashboard.timers.triggers.match.${item.matchType}`)"
          data-trigger-row
          :data-trigger-pattern="item.pattern"
          @click="pane.open(item.id)"
        >
          <template v-if="!item.isEnabled" #end>
            <StatusBadge tone="off" :label="$t('dashboard.timers.list.off')" />
          </template>
          <template v-if="can('chattriggers:write')" #trailing>
            <Switch
              :model-value="item.isEnabled"
              :aria-label="item.pattern"
              @update:model-value="toggle(item)"
            />
          </template>
        </SummaryRow>
      </ListPanel>
    </template>
    <template v-if="can('chattriggers:write')" #detail>
      <DetailEditorPane
        :open="row !== undefined"
        :idle-title="$t('dashboard.timers.triggers.list.pickTitle')"
        :idle-text="$t('dashboard.timers.triggers.list.pick')"
        :back-label="$t('dashboard.timers.back')"
        @back="pane.close"
      >
        <ChatTriggerEditor
          v-if="row"
          :key="row.id"
          :row="row"
          @remove="removeTrigger"
          @duplicated="pane.select"
        />
      </DetailEditorPane>
    </template>
  </ListDetail>
  <NewChatTriggerDialog v-model:open="creating" />
</template>
