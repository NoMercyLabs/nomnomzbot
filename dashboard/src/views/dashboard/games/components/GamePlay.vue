<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The chat games: the game that runs now (with a cancel that refunds), the games the bot can start, and the
// finished games.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import Play from '~icons/nnz/play';

import {
  useActiveGame,
  useCancelGame,
  useGameCatalog,
  useGameHistory,
  useStartGame,
  type GameCatalogEntry,
  type GameSession,
} from '@/api/games';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DateTime from '@/components/layout/DateTime.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { newestFirst, sortedByText } from '@/lib/order';
import { humanize, statusKey } from '@/lib/text';
import { durationText } from '@/lib/time';

import { gameName, sessionTone, winnerNames } from '../gameStatus';

const { t, te, n, locale } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();

const catalog = useGameCatalog(channelId);
const active = useActiveGame(channelId);
const history = useGameHistory(channelId);

const start = useStartGame(channelId);
const cancel = useCancelGame(channelId);

const catalogState = usePanelState(catalog, (rows) =>
  rows.length === 0);
const activeState = usePanelState(active, (session) =>
  session === null);
const historyState = usePanelState(history, (rows) =>
  rows.length === 0);

const confirming = ref(false);
const runningGame = computed(() => active.data.value ?? null);
const finished = computed(() =>
  (history.data.value ?? [])
    .filter((row) => row.id !== runningGame.value?.id)
    .sort(newestFirst((row) =>
      row.startedAt)));

function titleOf(gameType: string): string {
  return gameName({ t, te }, catalog.data.value, gameType);
}

const games = computed(() =>
  sortedByText(catalog.data.value ?? [], (entry) =>
    titleOf(entry.gameKey)));

// A maximum of 0 is no maximum.
function playersOf(entry: GameCatalogEntry): string {
  const min = Number(entry.minPlayers);
  const max = Number(entry.maxPlayers);

  return max === 0
    ? t('dashboard.games.catalog.playersFrom', { count: min, shown: n(min) })
    : t('dashboard.games.catalog.playerRange', { min: n(min), max: n(max) });
}

function catalogDetail(entry: GameCatalogEntry): string {
  const parts = [
    playersOf(entry),
    t('dashboard.games.catalog.lobby', {
      length: durationText(Number(entry.lobbyWindowSeconds) * 1000, locale.value),
    }),
  ];

  if (entry.requiresEntryFee) {
    parts.push(t('dashboard.games.catalog.entryFee'));
  }

  return parts.join(' · ');
}

function statusLabel(session: GameSession): string {
  return t(`dashboard.games.status.${statusKey(session.status)}`, humanize(session.status));
}

function players(session: GameSession): string {
  const count = Number(session.participantCount);

  return t('dashboard.games.active.players', { count, shown: n(count) });
}

function winnersLine(session: GameSession): string {
  const names = winnerNames(session);

  return names.length === 0
    ? ''
    : t('dashboard.games.history.winners', { count: names.length, names: names.join(', ') });
}

// A refused cancel keeps the dialog open, and the dialog says why.
function cancelRunning(): void {
  if (runningGame.value === null) return;

  cancel.mutate(runningGame.value.id, {
    onSuccess: (): void => {
      confirming.value = false;
    },
  });
}
</script>

<template>
  <PageBody>
    <PanelCard
      tier="lead"
      pad
      :title="t('dashboard.games.active.title')"
      :state="activeState"
      :empty-text="t('dashboard.games.active.empty')"
      :error-text="t('dashboard.games.active.error')"
      :error="active.error.value"
      @retry="active.refetch()"
    >
      <div v-if="runningGame" data-active-game class="flex flex-wrap items-center gap-3">
        <span class="font-medium">{{ titleOf(runningGame.gameType) }}</span>
        <StatusBadge :tone="sessionTone(runningGame.status)" :label="statusLabel(runningGame)" />
        <span class="text-sm text-muted-foreground">{{ players(runningGame) }}</span>
        <Button
          v-if="can('games:session:cancel')"
          data-cancel-game
          class="ms-auto"
          variant="outline"
          @click="confirming = true"
        >
          {{ t('dashboard.games.active.cancel') }}
        </Button>
      </div>
    </PanelCard>

    <PanelCard
      pad
      :title="t('dashboard.games.catalog.title')"
      :state="catalogState"
      :empty-text="t('dashboard.games.catalog.empty')"
      :error-text="t('dashboard.games.catalog.error')"
      :error="catalog.error.value"
      @retry="catalog.refetch()"
    >
      <ul class="divide-y">
        <li
          v-for="entry in games"
          :key="entry.gameKey"
          class="flex flex-wrap items-center gap-3 py-3 first:pt-0 last:pb-0"
        >
          <!-- The basis: an off button says why in a long line, so it drops under the game before it squeezes it. -->
          <div class="min-w-0 flex-1 basis-48">
            <span class="block font-medium">{{ titleOf(entry.gameKey) }}</span>
            <span class="block text-sm text-muted-foreground">{{ catalogDetail(entry) }}</span>
            <span class="block text-sm text-muted-foreground">
              {{ t('dashboard.games.catalog.keywords', { words: entry.inputKeywords.join(', ') }) }}
            </span>
          </div>
          <Button
            v-if="can('games:session:start')"
            :data-start-game="entry.gameKey"
            variant="outline"
            :loading="start.isPending.value && start.variables.value === entry.gameKey"
            :disabled="start.isPending.value"
            :disabled-reason="runningGame === null ? undefined : $t('common.off.gameRunning')"
            @click="start.mutate(entry.gameKey)"
          >
            <Play class="size-5" aria-hidden="true" />
            {{ t('dashboard.games.catalog.start') }}
          </Button>
        </li>
      </ul>
    </PanelCard>

    <PanelCard
      tier="quiet"
      pad
      :title="t('dashboard.games.history.title')"
      :state="historyState"
      :empty-text="t('dashboard.games.history.empty')"
      :error-text="t('dashboard.games.history.error')"
      :error="history.error.value"
      @retry="history.refetch()"
    >
      <ul class="divide-y">
        <li
          v-for="session in finished"
          :key="session.id"
          class="flex flex-wrap items-baseline gap-x-3 gap-y-1 py-2 first:pt-0 last:pb-0"
        >
          <span class="font-medium">{{ titleOf(session.gameType) }}</span>
          <span class="text-sm text-muted-foreground">{{ players(session) }}</span>
          <span class="text-sm text-muted-foreground tabular-nums">
            <DateTime :value="session.startedAt" variant="dateTime" />
          </span>
          <StatusBadge
            class="ms-auto"
            :tone="sessionTone(session.status)"
            :label="statusLabel(session)"
          />
          <span v-if="winnersLine(session)" data-game-winners class="w-full text-sm wrap-break-word">
            {{ winnersLine(session) }}
          </span>
        </li>
      </ul>
    </PanelCard>

    <ConfirmDialog
      v-model:open="confirming"
      :title="t('dashboard.games.active.cancelTitle')"
      :description="t('dashboard.games.active.cancelBody')"
      :consequences="[t('dashboard.games.active.cancelRefund')]"
      :action="t('dashboard.games.active.cancelConfirm')"
      :pending="cancel.isPending.value"
      @confirm="cancelRunning"
    />
  </PageBody>
</template>
