<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A viewer's own page in one channel: their tiles, their songs in the queue and their own recent messages.
// Every read is the viewer's own data only, and no moderation mark on a message is shown. The queue pushes
// come through the viewer music group, which needs a sign-in only, so an open or closed queue shows at once.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute } from 'vue-router';

import {
  useViewerChannel,
  useViewerMessages,
  useViewerQueue,
  useViewerSummary,
  type ViewerMessage,
  type ViewerQueuedSong,
  type ViewerSummary,
} from '@/api/viewer';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatStrip from '@/components/layout/StatStrip.vue';
import StatTile from '@/components/layout/StatTile.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';
import { useViewerMusicLive } from '@/realtime/useViewerMusicLive';
import { formatClock } from '@/views/dashboard/music/components/formatClock';

import StandingStatus from '../components/StandingStatus.vue';
import ViewerPage from '../components/ViewerPage.vue';

const { t } = useI18n();
const time = useTime();
const route = useRoute();

const channelName = computed<string>(() => String(route.params.channel ?? ''));
const channel = useViewerChannel(channelName);
const channelId = computed<string | null>(() => channel.data.value?.broadcasterId ?? null);

useViewerMusicLive(channelId);

const pageState = computed<'error' | 'ready'>(() =>
  channel.isError.value
    ? 'error'
    : 'ready');

const requestsClosed = computed<boolean>(
  () => channel.data.value?.isAcceptingRequests === false,
);

const summary = useViewerSummary(channelId);
const queue = useViewerQueue(channelId);
const queuePanel = usePanelState(queue, (data) =>
  data.songs.length === 0);
const messages = useViewerMessages(channelId);
const messagePanel = usePanelState(messages, (data) =>
  data.length === 0);
const lines = computed<readonly ViewerMessage[]>(() => messages.data.value ?? []);

const shown = computed<string>(() => channel.data.value?.channelName ?? channelName.value);
const songs = computed<readonly ViewerQueuedSong[]>(() => queue.data.value?.songs ?? []);

function day(iso: string | null | undefined): string {
  return time.date(iso);
}

function followLine(data: ViewerSummary): string {
  return data.followedAt
    ? day(data.followedAt)
    : t('viewer.me.stats.notFollowing');
}

/** Twitch sends the tier as 1000, 2000 or 3000. Null when the value is none of those. */
function tierNumber(subTier: string | null | undefined): number | null {
  switch (subTier) {
    case '1000':
      return 1;
    case '2000':
      return 2;
    case '3000':
      return 3;
    default:
      return null;
  }
}

function subLine(data: ViewerSummary): string {
  if (!data.isSubscribed)
    return t('viewer.me.stats.notSubbed');

  const tier = tierNumber(data.subTier);

  return tier === null
    ? t('viewer.me.stats.subbed')
    : t('viewer.me.stats.tier', { tier });
}

function liveLine(data: ViewerSummary): string {
  return data.isLive
    ? t('viewer.me.stats.liveYes')
    : t('viewer.me.stats.liveNo');
}

function place(song: ViewerQueuedSong): string {
  return t('viewer.me.queue.position', { n: Number(song.position) });
}

function retry(): void {
  void channel.refetch();
  void summary.refetch();
  void queue.refetch();
  void messages.refetch();
}
</script>

<template>
  <ViewerPage
    :title="$t('viewer.me.title', { channel: shown })"
    :state="pageState"
    :error-text="$t('viewer.me.notFound')"
    :retry-label="$t('viewer.me.retry')"
    :error="channel.error.value"
    @retry="retry"
  >
    <template v-if="channelId !== null" #status>
      <StandingStatus :channel-id="channelId" />
    </template>

    <template v-if="channel.data.value" #actions>
      <Button
        variant="outline"
        size="sm"
        as-child
        data-viewer-chat-link
      >
        <RouterLink :to="{ name: 'viewer-chat', params: { channel: channelName } }">
          {{ $t('viewer.me.chat') }}
        </RouterLink>
      </Button>
    </template>

    <div class="flex flex-col gap-6">
      <InlineNotice
        v-if="summary.isError.value"
        tone="error"
        :error="summary.error.value"
        compact
        data-viewer-stats-error
        @retry="summary.refetch()"
      >
        {{ $t('viewer.me.stats.error') }}
      </InlineNotice>
      <Skeleton
        v-else-if="summary.isPending.value"
        class="h-20 w-full"
        data-viewer-stats-loading
        :aria-busy="true"
      />
      <StatStrip v-else-if="summary.data.value" data-viewer-stats>
        <StatTile
          :label="$t('viewer.me.stats.messages')"
          :value="Number(summary.data.value.totalMessages)"
        />
        <StatTile
          :label="$t('viewer.me.stats.commands')"
          :value="Number(summary.data.value.totalCommandsUsed)"
        />
        <StatTile
          v-if="summary.data.value.songRequestsEnabled"
          :label="$t('viewer.me.stats.songs')"
          :value="Number(summary.data.value.totalSongRequests)"
        />
        <StatTile
          v-if="summary.data.value.pointsEnabled"
          :label="$t('viewer.me.stats.points')"
          :value="Number(summary.data.value.balance ?? 0)"
        />
        <StatTile
          :label="$t('viewer.me.stats.follow')"
          :value="followLine(summary.data.value)"
        />
        <StatTile :label="$t('viewer.me.stats.sub')" :value="subLine(summary.data.value)" />
        <StatTile :label="$t('viewer.me.stats.live')" :value="liveLine(summary.data.value)" />
      </StatStrip>

      <InlineNotice v-if="requestsClosed" tone="gated" data-queue-closed>
        {{ $t('viewer.me.queue.closed') }}
      </InlineNotice>

      <PanelCard
        v-if="summary.data.value?.songRequestsEnabled !== false"
        :title="$t('viewer.me.queue.title')"
        :description="$t('viewer.me.queue.description')"
        :state="queuePanel"
        :empty-text="$t('viewer.me.queue.empty')"
        :error-text="$t('viewer.me.queue.error')"
        data-viewer-queue
        :error="queue.error.value"
        @retry="queue.refetch()"
      >
        <RowGroup>
          <SummaryRow
            v-for="song in songs"
            :key="song.code ?? song.position"
            :title="song.trackName"
            :detail="song.artist"
            :meta="formatClock(Number(song.durationMs))"
          >
            <template #end>
              <span class="pr-3 text-sm font-medium tabular-nums">{{ place(song) }}</span>
            </template>
          </SummaryRow>
        </RowGroup>
        <template v-if="queue.data.value" #footer>
          <p class="text-sm text-muted-foreground">
            {{ $t('viewer.me.queue.total', { count: queue.data.value.queueLength }) }}
          </p>
        </template>
      </PanelCard>

      <PanelCard
        :title="$t('viewer.me.messages.title')"
        :description="$t('viewer.me.messages.description')"
        :state="messagePanel"
        :empty-text="$t('viewer.me.messages.empty')"
        :error-text="$t('viewer.me.messages.error')"
        data-viewer-messages
        :error="messages.error.value"
        @retry="messages.refetch()"
      >
        <RowGroup>
          <SummaryRow
            v-for="line in lines"
            :key="line.id"
            :title="line.text"
            :meta="time.dateTime(line.sentAt)"
          />
        </RowGroup>
      </PanelCard>
    </div>
  </ViewerPage>
</template>
