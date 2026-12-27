<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useIntervalFn, useNow } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';
import IconClock from '~icons/nnz/clock';
import IconController from '~icons/nnz/controller';
import IconUserAdd from '~icons/nnz/user-add';
import IconUsers from '~icons/nnz/users';

import { useHomeStats, type HomeStats } from '@/api/home';
import { useStreamHistory } from '@/api/stream';
import BoardCell from '@/components/layout/BoardCell.vue';
import BoardGrid from '@/components/layout/BoardGrid.vue';
import type { BoardPanel } from '@/components/layout/board';
import { formatCountdown } from '@/components/layout/formatCountdown';
import PageHeader from '@/components/layout/PageHeader.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useBotChoice } from '@/composables/useBotChoice';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useKickChannel } from '@/composables/useKickChannel';
import { useProviderName } from '@/composables/useProviderName';
import { useTime } from '@/composables/useTime';
import { formatDuration } from '@/views/dashboard/stream/formatDuration';

import { activityTitleKey } from './components/activityTitleKey';
import BotGuideCard from './components/BotGuideCard.vue';
import ConnectionsPanel from './components/ConnectionsPanel.vue';
import HappeningPanel from './components/HappeningPanel.vue';
import NeedsAttentionPanel from './components/NeedsAttentionPanel.vue';
import QuickActionsPanel from './components/QuickActionsPanel.vue';
import ReviewQueuePanel from './components/ReviewQueuePanel.vue';

const { t, n } = useI18n();
const time = useTime();
const router = useRouter();
const { channelId, current } = useCurrentChannel();
const { can } = useCan();
const { needsChoice, hasChoice } = useBotChoice();
const kickChannel = useKickChannel();
const { needsChoice: kickNeedsChoice } = useBotChoice(kickChannel);
const platformName = useProviderName();

// One card asks at a time: the open channel first, then Kick once its chat has an answer.
const cardPlatform = computed<'twitch' | 'kick' | null>(() => {
  if (needsChoice.value) {
    return current.value?.provider === 'kick'
      ? 'kick'
      : 'twitch';
  }

  return hasChoice.value && kickNeedsChoice.value
    ? 'kick'
    : null;
});

const statsQuery = useHomeStats(channelId);
const historyQuery = useStreamHistory(channelId);

const stats = computed<HomeStats | null>(() => statsQuery.data.value ?? null);
// Until the stats arrive the header claims nothing: no Offline badge, no stream line, no action.
const loaded = computed(() => stats.value !== null);
const live = computed(() => stats.value?.isLive === true);
const noStream = computed(() => stats.value?.hasStream === false);

const statusLabel = computed<string>(() =>
  live.value
    ? t('dashboard.home.live', {
        platforms: (stats.value?.platformsLive ?? []).map(platformName).join(', '),
      })
    : t('dashboard.home.offline'),
);

const category = computed(() => stats.value?.gameName ?? '');
// The bot reports the uptime at fetch time; the clock counts on from there between fetches.
const now = useNow({ scheduler: (tick: () => void) => useIntervalFn(tick, 1000) });
const uptime = computed(() => {
  const elapsedMs = now.value.getTime() - statsQuery.dataUpdatedAt.value;
  const sinceFetch = Math.max(0, Math.floor(elapsedMs / 1000));

  return formatCountdown(Number(stats.value?.uptime ?? 0) + sinceFetch);
});

// A count the bot did not send stays empty.
function counted(count: HomeStats['viewerCount'] | undefined): string {
  if (count === undefined) {
    return '';
  }

  return n(Number(count));
}

// Each number stands on its own with an icon, so the eye finds it without reading a sentence.
const liveStats = computed(() => [
  {
    key: 'uptime',
    icon: IconClock,
    value: uptime.value,
  },
  {
    key: 'viewers',
    icon: IconUsers,
    value: counted(stats.value?.viewerCount),
  },
  {
    key: 'followers',
    icon: IconUserAdd,
    value: counted(stats.value?.followerCount),
  },
] as const);

// A stream the bot never closed has no end or length, so offline shows nothing rather than a guess.
const lastStream = computed(() =>
  historyQuery.data.value?.find((past) => past.endedAt && past.durationSeconds != null),
);

const lastStreamLine = computed<string>(() => {
  const past = lastStream.value;

  if (!past?.endedAt)
    return '';

  return t('dashboard.home.lastStream', {
    date: time.weekdayTime(past.endedAt),
    length: formatDuration(Number(past.durationSeconds)),
  });
});

const hasStreamLine = computed(() => loaded.value && (live.value || lastStreamLine.value !== ''));

// The one primary action follows the stream: chat while live, the stream setup while offline.
const primaryRoute = computed<{ name: string; label: string } | null>(() => {
  if (!loaded.value)
    return null;

  const next: { name: string; label: string } = live.value
    ? { name: 'dashboard-chat', label: t('dashboard.home.openChat') }
    : { name: 'dashboard-stream', label: t('dashboard.home.editStream') };

  return router.hasRoute(next.name)
    ? next
    : null;
});

// Each panel shows only to a person who holds the key its data is read with.
const panelKeys = {
  queue: 'moderation:queue:read',
  attention: 'dashboard:read',
  connections: 'integration:read',
  quick: 'dashboard:read',
  happening: 'dashboard:read',
} as const satisfies Record<string, string>;

const allPanels = computed(() => [
  { id: 'queue', label: t('dashboard.home.queue.title') },
  { id: 'attention', label: t('dashboard.home.attention.title') },
  { id: 'connections', label: t('dashboard.home.connections.title') },
  { id: 'quick', label: t('dashboard.home.quick.title') },
  {
    id: 'happening',
    label: t(activityTitleKey(live.value, noStream.value)),
  },
] as const satisfies readonly BoardPanel[]);

const panels = computed(() => allPanels.value.filter((panel) => can(panelKeys[panel.id])));
</script>

<template>
  <PageHeader :title="t('dashboard.home.title')">
    <template v-if="loaded" #status>
      <StatusBadge :tone="live ? 'ok' : 'off'" :label="statusLabel" />
    </template>
    <!-- The header's second row holds the stream line, as the mockup's head-bar does. -->
    <template v-if="hasStreamLine" #bar>
      <ul
        v-if="live"
        data-slot="stream-line"
        class="flex min-w-0 flex-wrap items-center gap-x-6 gap-y-1 text-muted-foreground @max-md:gap-x-4"
      >
        <!-- A narrow header keeps the icons and numbers on one row; the words stay for screen readers. -->
        <li v-for="stat in liveStats" :key="stat.key" class="flex items-center gap-1.5">
          <component :is="stat.icon" class="size-4" aria-hidden="true" />
          <b class="font-semibold tabular-nums text-foreground">{{ stat.value }}</b>
          <span class="@max-md:sr-only">{{ t(`dashboard.home.liveStats.${stat.key}`) }}</span>
        </li>
        <li v-if="category" class="flex min-w-0 max-w-full">
          <Badge
            variant="outline"
            :title="t('dashboard.home.liveStats.category')"
            class="min-w-0 max-w-full shrink gap-1.5"
          >
            <IconController class="size-3.5" aria-hidden="true" />
            <span data-category-name class="truncate">{{ category }}</span>
          </Badge>
        </li>
      </ul>
      <span v-else data-slot="stream-line" class="text-muted-foreground">{{ lastStreamLine }}</span>
    </template>
    <template v-if="primaryRoute" #actions>
      <!-- While nobody speaks in chat yet, picking who does is the one thing to do first. -->
      <Button as-child :variant="cardPlatform ? 'outline' : 'default'">
        <RouterLink :to="{ name: primaryRoute.name }">{{ primaryRoute.label }}</RouterLink>
      </Button>
    </template>
  </PageHeader>

  <div v-if="cardPlatform" class="px-6 pt-4 max-md:px-4">
    <BotGuideCard :platform="cardPlatform" />
  </div>

  <!-- Connections lines up with the header's "Edit stream info" button, which fits each row on one line (Stoney,
       2026-12-07: "just enough space to fit everything in one row"). -->
  <BoardGrid
    :panels="panels"
    :rows="2"
    :side="can(panelKeys.connections) ? '19.75rem' : undefined"
  >
    <BoardCell v-if="can(panelKeys.queue)" panel="queue" :span="5">
      <ReviewQueuePanel :live="live" />
    </BoardCell>

    <BoardCell v-if="can(panelKeys.attention)" panel="attention" :span="4">
      <NeedsAttentionPanel />
    </BoardCell>

    <BoardCell v-if="can(panelKeys.connections)" panel="connections" :span="1" :rows="2">
      <ConnectionsPanel />
    </BoardCell>

    <BoardCell v-if="can(panelKeys.quick)" panel="quick" :span="5">
      <QuickActionsPanel />
    </BoardCell>

    <BoardCell v-if="can(panelKeys.happening)" panel="happening" :span="4">
      <HappeningPanel :live="live" :no-stream="noStream" />
    </BoardCell>
  </BoardGrid>
</template>
