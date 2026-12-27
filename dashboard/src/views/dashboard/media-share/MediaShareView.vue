<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Media share page, built around the queue viewers fill with clips and videos. The rules for what the bot
// accepts sit in a drawer behind the Settings button, so the queue is the whole page.
import SettingsFader from '~icons/nnz/settings-fader';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDecideMediaShare,
  useMediaShareConfig,
  useMediaSharePlayback,
  useMediaSharePlayer,
  useMediaShareQueue,
  useReorderMediaShare,
  type MediaPlaybackCommand,
  type MediaShareQueue,
  type MediaShareRequest,
} from '@/api/mediaShare';
import { useRequiredOverlays } from '@/api/widgets';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import PanelBeside from '@/components/layout/PanelBeside.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import SidePanel from '@/components/layout/SidePanel.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';

import MediaSharePlayer from './components/MediaSharePlayer.vue';
import MediaShareQueueRow from './components/MediaShareQueueRow.vue';
import MediaShareQueueSection from './components/MediaShareQueueSection.vue';
import MediaShareSettings from './components/MediaShareSettings.vue';
import { groupQueue, type QueueSection } from './queueSections';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const queueQuery = useMediaShareQueue(channelId);
const configQuery = useMediaShareConfig(channelId);
const decide = useDecideMediaShare(channelId);
const reorder = useReorderMediaShare(channelId);
const playerQuery = useMediaSharePlayer(channelId);
const playback = useMediaSharePlayback(channelId);
const overlaysQuery = useRequiredOverlays(channelId, () =>
  can('widget:read'));

// Without the read (or before it loads) the page cannot tell, so it stays quiet rather than warn falsely.
const overlayLoaded = computed<boolean>(() => {
  const overlays = overlaysQuery.data.value;

  if (!can('widget:read') || overlays === undefined)
    return true;

  return overlays.some((overlay): boolean => overlay.key === 'media_share' && overlay.widget.isAttached === true);
});

const settingsOpen = ref<boolean>(false);
const removing = ref<MediaShareRequest | null>(null);
const confirmOpen = ref<boolean>(false);

const rows = computed<MediaShareRequest[]>(() => queueQuery.data.value?.rows ?? []);
// The bot sends the history last, so every row that is not loaded yet is an older history row.
const remaining = computed<number>(() => (queueQuery.data.value?.total ?? 0) - rows.value.length);
const current = computed<MediaShareRequest | null>(() =>
  rows.value.find((row): boolean => row.status === 'playing') ?? null);
const sections = computed(() => groupQueue(rows.value));
const approved = computed<MediaShareRequest[]>(() =>
  rows.value.filter((row): boolean => row.status === 'approved'),
);
const waiting = computed<number>(
  () => rows.value.filter((row): boolean => row.status !== 'played' && row.status !== 'rejected' && row.status !== 'skipped').length,
);

const queueState = usePanelState(
  queueQuery,
  (queue: MediaShareQueue): boolean => queue.rows.length === 0,
);

function sectionCount(section: QueueSection): number {
  return section.key === 'history'
    ? section.rows.length + remaining.value
    : section.rows.length;
}

// A finished item was played or its points went back when it was skipped, so the text promises no refund.
const removeText = computed<string>(() =>
  removing.value?.status === 'approved'
    ? t('dashboard.mediaShare.remove.description')
    : t('dashboard.mediaShare.remove.historyDescription'));

function position(row: MediaShareRequest): number {
  return approved.value.findIndex((item): boolean => item.id === row.id) + 1;
}

function playPosition(row: MediaShareRequest): number | null {
  return row.status === 'approved'
    ? position(row)
    : null;
}

function move(row: MediaShareRequest, step: number): void {
  reorder.mutate({ id: row.id, position: position(row) + step });
}

function command(name: MediaPlaybackCommand, value?: number | string): void {
  playback.mutate({ command: name, value });
}

// The queue's own skip route: it also ends what plays, and a Moderator may use it.
function skipCurrent(): void {
  if (current.value === null) return;

  decide.mutate({ id: current.value.id, action: 'skip' });
}

// The bot puts the item first, ends what plays and loads it.
function playNow(row: MediaShareRequest): void {
  command('play_now', row.id);
}

// A played or skipped item goes back to the front of the queue, and plays when nothing else does.
function replay(row: MediaShareRequest): void {
  command('replay', row.id);
}

function askRemove(row: MediaShareRequest): void {
  removing.value = row;
  confirmOpen.value = true;
}

function confirmRemove(): void {
  if (removing.value === null) return;

  decide.mutate({ id: removing.value.id, action: 'reject' });
  confirmOpen.value = false;
}
</script>

<template>
  <PageHeader :title="$t('dashboard.mediaShare.title')">
    <template #actions>
      <Button
        v-if="can('media:read')"
        variant="outline"
        data-action="open-settings"
        @click="settingsOpen = true"
      >
        <SettingsFader aria-hidden="true" />
        {{ $t("dashboard.mediaShare.config.title") }}
      </Button>
    </template>
  </PageHeader>
  <PanelBeside>
    <PageBody>
      <MediaSharePlayer
        v-if="can('media:read')"
        :current="current"
        :player="playerQuery.data.value ?? null"
        :has-next="approved.length > 0"
        :can-control="can('pipelines:write')"
        :can-skip="can('media:moderate')"
        :busy="playback.isPending.value"
        :overlay-loaded="overlayLoaded"
        @command="command"
        @skip="skipCurrent"
      />
      <PanelCard
        v-if="can('media:read')"
        :title="$t('dashboard.mediaShare.queue.title')"
        :description="
          waiting > 0
            ? $t('dashboard.mediaShare.queue.waiting', { count: waiting })
            : undefined
        "
        :state="queueState"
        :empty-text="$t('dashboard.mediaShare.queue.empty')"
        :error-text="$t('dashboard.mediaShare.queue.error')"
        @retry="queueQuery.refetch()"
      >
        <!-- list-order: the sections follow the life of a request (playing, waiting, done), set by groupQueue -->
        <MediaShareQueueSection
          v-for="section in sections"
          :key="section.key"
          :kind="section.key"
          :title="$t(`dashboard.mediaShare.queue.section.${section.key}`)"
          :count="sectionCount(section)"
        >
          <!-- list-order: the play queue; its order is the play order the person can move up and down -->
          <MediaShareQueueRow
            v-for="row in section.rows"
            :key="row.id"
            :row="row"
            :position="playPosition(row)"
            :can-move-up="row.status === 'approved' && position(row) > 1"
            :can-move-down="row.status === 'approved' && position(row) < approved.length"
            @decide="(action) => decide.mutate({ id: row.id, action })"
            @move="(step) => move(row, step)"
            @play-now="playNow(row)"
            @replay="replay(row)"
            @remove="askRemove(row)"
          />
        </MediaShareQueueSection>
        <template v-if="queueQuery.hasNextPage.value" #footer>
          <ShowMoreFooter :remaining="remaining" @more="queueQuery.fetchNextPage()" />
        </template>
      </PanelCard>
    </PageBody>
    <template #panel>
      <SidePanel
        v-if="can('media:read')"
        v-model:open="settingsOpen"
        class="data-[side=right]:h-dvh data-[side=right]:max-h-dvh"
        :label="$t('dashboard.mediaShare.config.title')"
      >
        <MediaShareSettings flush :query="configQuery" :channel-id="channelId" />
      </SidePanel>
    </template>
  </PanelBeside>
  <ConfirmDialog
    v-model:open="confirmOpen"
    :title="$t('dashboard.mediaShare.remove.title')"
    :description="removeText"
    :action="$t('dashboard.mediaShare.queue.remove')"
    @confirm="confirmRemove"
  >
    <p v-if="removing" class="text-sm font-medium">
      {{ removing.title ?? removing.sourceUrl }}
    </p>
  </ConfirmDialog>
</template>
