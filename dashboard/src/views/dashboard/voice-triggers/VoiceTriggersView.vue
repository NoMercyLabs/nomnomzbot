<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Voice triggers page: the channel's spoken words on the left, the open one on the right.
// The open trigger lives in the address (?voice=), so a refresh or a link keeps it.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDeleteVoiceTrigger,
  useUpdateVoiceTrigger,
  useVoiceListenerLink,
  useVoiceListenerState,
  useVoiceTriggers,
  type VoiceTrigger,
} from '@/api/voiceTriggers';
import CopyLinkButton from '@/components/layout/CopyLinkButton.vue';
import DetailEditorPane from '@/components/layout/DetailEditorPane.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import ListDetail from '@/components/layout/ListDetail.vue';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PageActionFooter from '@/components/layout/PageActionFooter.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import EmptyState from '@/components/layout/EmptyState.vue';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useScreenFrom } from '@/composables/useLayout';
import { recordSortValue, useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useQueryPane } from '@/composables/useQueryPane';
import { errorText } from '@/lib/errors';

import NewVoiceTriggerDialog from './components/NewVoiceTriggerDialog.vue';
import VoiceListenerHeader from './components/VoiceListenerHeader.vue';
import VoiceTriggerEditor from './components/VoiceTriggerEditor.vue';

const creating = ref(false);

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
// Creating and editing need voicetriggers:write; a reader sees the list only.
const canWrite = computed<boolean>(() => can('voicetriggers:write'));
const triggers = useVoiceTriggers(channelId);
const listener = useVoiceListenerLink(channelId);
const listenerState = useVoiceListenerState(channelId);
// Without the link the popout button stays off, so the page says why.
const listenerFailed = computed<boolean>(() =>
  listener.isError.value || listenerState.isError.value);

function retryListener(): void {
  void listener.refetch();
  void listenerState.refetch();
}

const update = useUpdateVoiceTrigger(channelId);
const remove = useDeleteVoiceTrigger(channelId);

const panel = usePanelState(triggers, (data: VoiceTrigger[]): boolean =>
  data.length === 0);

type VoiceSort = 'name' | 'uses' | 'lastRun';

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<VoiceSort>('voice-triggers', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'uses',
    label: t('listSort.keys.uses'),
    newestFirst: true,
  },
  {
    value: 'lastRun',
    label: t('listSort.keys.lastRun'),
    newestFirst: true,
  },
]);
const search = ref('');

// A voice trigger is named by its word; Most used is how often it was heard.
const rows = computed<VoiceTrigger[]>(() => {
  const needle = search.value.trim().toLowerCase();
  const found = (triggers.data.value ?? []).filter((item): boolean =>
    item.word.toLowerCase().includes(needle));

  return sort.sorted(found, (item, key) =>
    key === 'uses'
      ? Number(item.currentCount)
      : recordSortValue({ name: item.word, lastRanAt: item.lastFiredAt }, key));
});

const pane = useQueryPane('voice');
const selected = pane.id;
const row = computed<VoiceTrigger | undefined>(() =>
  (triggers.data.value ?? []).find((item): boolean => item.id === selected.value),
);

// Why the last switch or delete was refused; the next one clears it.
const refused = computed<Error | null>(() => update.error.value ?? remove.error.value);

// A reader has no editor, so a tap keeps the list where it is.
function openRow(id: string): void {
  if (canWrite.value) {
    pane.open(id);
  }
}

function flip(item: VoiceTrigger): void {
  remove.reset();
  update.mutate({ triggerId: item.id, change: { isEnabled: !item.isEnabled } });
}

function removeTrigger(item: VoiceTrigger): void {
  pane.close();
  update.reset();
  remove.mutate(item.id);
}</script>

<template>
  <PageHeader
    :title="$t('dashboard.voiceTriggers.title')"
  >
    <template #actions>
      <!-- Below the tablet width the listener and the new button move into the frame's sticky action footer. -->
      <PageActionFooter>
        <div class="flex flex-wrap items-center gap-3">
          <VoiceListenerHeader
            :triggers="triggers.data.value"
            :open="listenerState.data.value"
            :link="listener.data.value"
          />
          <CopyLinkButton
            v-if="listener.data.value"
            data-voice-listener-link
            :url="listener.data.value"
            :label="$t('dashboard.voiceTriggers.list.copyListener')"
          />
        </div>
      </PageActionFooter>
      <PageCreateButton
        :label="$t('dashboard.voiceTriggers.new')"
        :disabled-reason="canWrite ? undefined : $t('common.readOnly')"
        @create="creating = true"
      />
    </template>
    <template v-if="tablet" #bar>
      <!-- Like Commands: the sort leads the bar over the list; on a phone it sits in the list's own head. -->
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <ListDetail :show-detail="canWrite && row !== undefined">
    <template #list>
      <InlineNotice
        v-if="listenerFailed"
        class="mb-3"
        tone="error"
        :error="listener.error.value ?? listenerState.error.value"
        compact
        data-listener-error
        :on-retry="retryListener"
      >
        {{ $t('dashboard.voiceTriggers.listener.error') }}
      </InlineNotice>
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
        data-voice-list
        :title="$t('dashboard.voiceTriggers.list.title')"
        :placeholder="$t('dashboard.voiceTriggers.list.search')"
        :count="$t('dashboard.voiceTriggers.list.count', { count: rows.length })"
        :state="panel"
        :error-text="$t('dashboard.voiceTriggers.list.error')"
        :error="triggers.error.value"
        @retry="triggers.refetch()"
      >
        <template v-if="!tablet" #actions>
          <ListSort v-bind="sort.control.value" />
        </template>
        <template #empty>
          <EmptyState kind="none" :description="$t('dashboard.voiceTriggers.list.empty')">
            <template v-if="canWrite" #action>
              <Button type="button" size="sm" variant="outline" @click="creating = true">{{
                $t('dashboard.voiceTriggers.list.makeFirst')
              }}</Button>
            </template>
          </EmptyState>
        </template>
        <EmptyState
          v-if="rows.length === 0"
          kind="noMatch"
          :description="$t('dashboard.voiceTriggers.list.noMatch')"
        />
        <SummaryRow
          v-for="item in rows"
          v-else
          :key="item.id"
          :pick="canWrite"
          :selected="canWrite && item.id === selected"
          :title="item.word"
          :detail="$t('dashboard.voiceTriggers.list.heard', { count: Number(item.currentCount) })"
          data-voice-row
          :data-voice-word="item.word"
          @click="openRow(item.id)"
        >
          <template v-if="!item.isEnabled && canWrite" #end>
            <StatusBadge tone="off" :label="$t('common.state.off')" />
          </template>
          <template #trailing>
            <GatedSwitch
              action="voicetriggers:write"
              :model-value="item.isEnabled"
              :aria-label="$t('dashboard.voiceTriggers.list.toggle', { word: item.word })"
              @update:model-value="flip(item)"
            />
          </template>
        </SummaryRow>
      </ListPanel>
    </template>
    <template v-if="canWrite" #detail>
      <DetailEditorPane
        :open="row !== undefined"
        :idle-title="$t('dashboard.voiceTriggers.list.pickTitle')"
        :idle-text="$t('dashboard.voiceTriggers.list.pick')"
        :back-label="$t('dashboard.voiceTriggers.back')"
        @back="pane.close()"
      >
        <VoiceTriggerEditor v-if="row" :key="row.id" :row="row" @remove="removeTrigger" />
      </DetailEditorPane>
    </template>
  </ListDetail>
  <NewVoiceTriggerDialog v-model:open="creating" /></template>
