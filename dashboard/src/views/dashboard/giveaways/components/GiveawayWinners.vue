<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The winners of the open giveaway: whether their code arrived, showing that code, and a redraw.
// A redraw asks first, because it takes the win away.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import Eye from '~icons/nnz/eye';
import Rotate from '~icons/nnz/rotate';
import Trophy from '~icons/nnz/trophy';

import {
  useGiveawayWinners,
  useRedrawWinner,
  useRevealWinnerCode,
  type GiveawayWinner,
} from '@/api/giveaways';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { humanize } from '@/lib/text';

const props = defineProps<{ giveawayId: string }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const winners = useGiveawayWinners(channelId, () => props.giveawayId);
const redraw = useRedrawWinner(channelId, () => props.giveawayId);
const state = usePanelState(winners, (rows) =>
  rows.length === 0);

const reveal = useRevealWinnerCode(() => props.giveawayId);
const codes = ref<Record<string, string>>({});

function statusOf(winner: GiveawayWinner): string {
  return t(`dashboard.giveaways.winnerStatus.${winner.status}`, humanize(winner.status));
}

function detailOf(winner: GiveawayWinner): string | undefined {
  const code = codes.value[winner.id];

  if (code !== undefined)
    return t('dashboard.giveaways.code', { code });

  if (winner.whisperDelivered === false)
    return t('dashboard.giveaways.notDelivered');

  return winner.isRedraw
    ? t('dashboard.giveaways.redrawn')
    : undefined;
}

function canReveal(winner: GiveawayWinner): boolean {
  return Boolean(winner.assignedCodeId) && can('giveaways:codes:read');
}

async function showCode(winnerId: string): Promise<void> {
  codes.value[winnerId] = await reveal.mutateAsync(winnerId);
}

const replacing = ref<GiveawayWinner | null>(null);

function replaceOpen(open: boolean): void {
  if (!open) {
    replacing.value = null;
  }
}

function confirmRedraw(): void {
  const winner = replacing.value;

  replacing.value = null;

  if (winner !== null) {
    redraw.mutate(winner.id);
  }
}
</script>

<template>
  <PanelCard
    bare
    :title="$t('dashboard.giveaways.winnersTitle')"
    :state="state"
    :empty-text="$t('dashboard.giveaways.winnersEmpty')"
    :error-text="$t('dashboard.giveaways.winnersError')"
    :error="winners.error.value"
    @retry="winners.refetch()"
  >
    <RowGroup>
      <SummaryRow
        v-for="winner in winners.data.value"
        :key="winner.id"
        data-winner-row
        :title="winner.viewerDisplayName"
        :detail="detailOf(winner)"
      >
        <template #leading>
          <Trophy class="size-4 flex-none text-muted-foreground" aria-hidden="true" />
        </template>
        <template #end>
          <StatusBadge tone="off" :label="statusOf(winner)" />
        </template>
        <template v-if="can('giveaways:write') || canReveal(winner)" #trailing>
          <Button
            v-if="canReveal(winner)"
            type="button"
            variant="ghost"
            size="icon"
            data-winner-reveal
            :aria-label="$t('dashboard.giveaways.reveal')"
            :title="$t('dashboard.giveaways.reveal')"
            :loading="reveal.isPending.value && reveal.variables.value === winner.id"
            :disabled="reveal.isPending.value"
            @click="showCode(winner.id)"
          >
            <Eye class="size-5" />
          </Button>
          <!-- A replaced winner cannot be drawn again: the server refuses it. -->
          <Button
            v-if="winner.status !== 'redrawn' && can('giveaways:write')"
            type="button"
            variant="ghost"
            size="icon"
            data-winner-redraw
            :aria-label="$t('dashboard.giveaways.redraw')"
            :title="$t('dashboard.giveaways.redraw')"
            :loading="redraw.isPending.value && redraw.variables.value === winner.id"
            :disabled="redraw.isPending.value"
            @click="replacing = winner"
          >
            <Rotate class="size-5" />
          </Button>
        </template>
      </SummaryRow>
    </RowGroup>
  </PanelCard>
  <ConfirmDialog
    :open="replacing !== null"
    :title="$t('dashboard.giveaways.confirm.redrawTitle', {
      name: replacing?.viewerDisplayName ?? '',
    })"
    :description="$t('dashboard.giveaways.confirm.redrawDescription')"
    :action="$t('dashboard.giveaways.redraw')"
    @update:open="replaceOpen"
    @confirm="confirmRedraw"
  />
</template>
