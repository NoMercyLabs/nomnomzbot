<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The pending-rewards queue: a row of filter chips (All, then each reward with requests waiting), and below
// it the unfulfilled requests of that filter at the full width of the card. Complete marks a request done;
// reject refunds the viewer's points, so it asks first. Completing many at once asks first too.
import { useLocalStorage } from '@vueuse/core';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import Check from '~icons/nnz/check';
import CheckDouble from '~icons/nnz/check-double';
import Cross from '~icons/nnz/cross';
import Gem from '~icons/nnz/gem';

import { useChannelAccess } from '@/api/access';
import {
  useRedemptionDecision,
  useRedemptions,
  useRewards,
  type Redemption,
  type RedemptionAction,
  type Reward,
} from '@/api/rewards';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Toggle } from '@/components/ui/toggle';
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { byText } from '@/lib/order';
import { agoText } from '@/lib/time';

import RewardTimers from './RewardTimers.vue';

const allRewards = 'all';

const { t, locale } = useI18n();
const { channelId } = useCurrentChannel();
const access = useChannelAccess(channelId);

const queue = useRedemptions(channelId);
const rewards = useRewards(channelId);
const decision = useRedemptionDecision(channelId);

const canComplete = computed(() => access.can('reward:redemption:fulfill'));
const canReject = computed(() => access.can('reward:redemption:refund'));
const canDecide = computed(() => canComplete.value || canReject.value);
const state = usePanelState(queue);

// The chosen filter is a view preference, so it is kept across reloads and page switches.
const chosen = useLocalStorage('nnz.channelPoints.redemptionFilter', allRewards);
const selected = ref<string[]>([]);
const rejecting = ref<string[]>([]);
const completing = ref<string[]>([]);

const pending = computed<Redemption[]>(() =>
  (queue.data.value ?? []).filter((row) =>
    row.status === 'unfulfilled'));

type Filter = {
  id: string;
  title: string;
  count: number;
  reward: Reward | null;
};

// A redemption carries Twitch's reward id and the reward list carries ours, so the two meet on the title,
// which Twitch keeps unique per channel.
function rowsOf(reward: Reward): Redemption[] {
  return pending.value.filter((row) =>
    row.rewardTitle === reward.title);
}

const filters = computed<Filter[]>(() => {
  const perReward = (reward: Reward) => ({
    id: reward.id,
    title: reward.title,
    count: rowsOf(reward).length,
    reward,
  }) as const satisfies Filter;
  const everything: Filter = {
    id: allRewards,
    title: t('dashboard.channelPoints.redemptions.all'),
    count: pending.value.length,
    reward: null,
  };

  // A reward with nothing waiting has nothing to filter; the chosen one stays, so it can say it is empty.
  const waiting = (rewards.data.value ?? [])
    .map(perReward)
    .filter((entry) =>
      entry.count > 0 || entry.id === chosen.value)
    .sort(byText((entry) =>
      entry.title));

  return [everything, ...waiting];
});

function rewardOf(row: Redemption): Reward | undefined {
  return (rewards.data.value ?? []).find((reward) =>
    reward.title === row.rewardTitle);
}

function colorOf(row: Redemption): { backgroundColor: string } | undefined {
  const color = rewardOf(row)?.backgroundColor;

  return color
    ? { backgroundColor: color }
    : undefined;
}

// A remembered reward that no longer exists falls back to All.
const filter = computed<string>(() =>
  filters.value.some((entry) =>
    entry.id === chosen.value)
    ? chosen.value
    : allRewards);

const visible = computed<Redemption[]>(() => {
  const reward = filters.value.find((entry) =>
    entry.id === filter.value)?.reward;

  return reward
    ? rowsOf(reward)
    : pending.value;
});

const chosenIds = computed<string[]>(() =>
  visible.value
    .map((row) => row.redemptionId)
    .filter((id) =>
      selected.value.includes(id)));

// Like Twitch, the section's Reject all / Complete all stay in place: they act on the ticked rows, or on
// every row of the open section when nothing is ticked.
const bulkIds = computed<string[]>(() =>
  chosenIds.value.length > 0
    ? chosenIds.value
    : visible.value.map((row) =>
        row.redemptionId));

const allChosen = computed<boolean | 'indeterminate'>(() => {
  if (chosenIds.value.length === 0)
    return false;

  return chosenIds.value.length === visible.value.length
    ? true
    : 'indeterminate';
});

function pick(id: string): void {
  chosen.value = id;
  selected.value = [];
}

function toggle(id: string, on: boolean | 'indeterminate'): void {
  const others = selected.value.filter((entry) =>
    entry !== id);

  selected.value = on === true
    ? [...others, id]
    : others;
}

function toggleAll(on: boolean | 'indeterminate'): void {
  selected.value = on === true
    ? visible.value.map((row) =>
        row.redemptionId)
    : [];
}

// The row whose own answer is on its way shows that it is busy.
function isCompleting(id: string): boolean {
  const sent = decision.variables.value;

  return decision.isPending.value && sent?.action === 'fulfill' && sent.ids.includes(id);
}

function decide(ids: string[], action: RedemptionAction): void {
  // Not onError: a call-site onError takes the failure over, and the save's toast stays away.
  decision.mutate(
    { ids, action },
    {
      onSettled: (_data, error) => {
        if (error !== null) {
          void queue.refetch();
        }
      },
    },
  );

  selected.value = selected.value.filter((id) =>
    !ids.includes(id));
}

function confirmReject(): void {
  decide(rejecting.value, 'refund');
  rejecting.value = [];
}

function confirmComplete(): void {
  decide(completing.value, 'fulfill');
  completing.value = [];
}

function completeOpen(open: boolean): void {
  if (!open) {
    completing.value = [];
  }
}

function when(row: Redemption): string {
  return agoText(row.redeemedAt, new Date(), locale.value);
}

function rejectOpen(open: boolean): void {
  if (!open) {
    rejecting.value = [];
  }
}
</script>

<template>
  <PanelCard
    tier="lead"
    :title="$t('dashboard.channelPoints.redemptions.title')"
    :state="state"
    :error-text="$t('dashboard.channelPoints.redemptions.error')"
    :error="queue.error.value"
    @retry="queue.refetch()"
  >
    <template #actions>
      <span class="text-sm text-muted-foreground tabular-nums">
        {{ $t('dashboard.channelPoints.redemptions.range', { count: visible.length }) }}
      </span>
    </template>

    <div class="flex h-full min-h-0 flex-col gap-3">
      <RewardTimers />
      <nav
        class="flex flex-none flex-wrap gap-1.5"
        :aria-label="$t('dashboard.channelPoints.redemptions.filterLabel')"
      >
        <Toggle
          v-for="entry in filters"
          :key="entry.id"
          variant="outline"
          size="sm"
          :model-value="filter === entry.id"
          :data-redemption-filter="entry.id"
          class="max-w-full gap-2 font-medium"
          @update:model-value="pick(entry.id)"
        >
          <span
            v-if="entry.reward !== null"
            class="size-2.5 flex-none rounded-full bg-muted-foreground"
            :style="entry.reward.backgroundColor
              ? { backgroundColor: entry.reward.backgroundColor }
              : undefined"
            aria-hidden="true"
          />
          <span class="min-w-0 truncate">{{ entry.title }}</span>
          <span data-redemption-count class="text-muted-foreground tabular-nums">{{ entry.count }}</span>
        </Toggle>
      </nav>

      <div class="flex min-h-0 min-w-0 flex-1 flex-col">
        <p
          v-if="visible.length === 0"
          class="flex min-h-0 flex-1 items-center justify-center p-6 text-center text-sm text-muted-foreground"
        >
          {{ $t(filter === 'all'
            ? 'dashboard.channelPoints.redemptions.empty'
            : 'dashboard.channelPoints.redemptions.emptyFilter') }}
        </p>

        <div v-if="canDecide && visible.length > 0" class="flex min-h-9 flex-none items-center gap-3 px-(--row-pad-x)">
          <Checkbox
            data-redemption-select-all
            :model-value="allChosen"
            :aria-label="$t('dashboard.channelPoints.redemptions.selectAll')"
            @update:model-value="toggleAll"
          />
          <span class="text-sm text-muted-foreground">
            {{ $t('dashboard.channelPoints.redemptions.selectAll') }}
          </span>
        </div>

        <!-- list-order: the fulfilment queue keeps the order the server holds it in, first redeemed first -->
        <ul v-if="visible.length > 0" class="flex min-h-0 flex-1 flex-col overflow-y-auto">
          <li
            v-for="row in visible"
            :key="row.redemptionId"
            :data-redemption-item="row.redemptionId"
            class="flex min-h-14 shrink-0 items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-2 hover:bg-accent/50"
          >
            <Checkbox
              v-if="canDecide"
              data-redemption-select
              :model-value="selected.includes(row.redemptionId)"
              :aria-label="$t('dashboard.channelPoints.redemptions.selectRow', { title: row.rewardTitle, name: row.userDisplayName })"
              @update:model-value="toggle(row.redemptionId, $event)"
            />
            <span
              class="grid size-8 flex-none place-content-center overflow-hidden rounded-md bg-muted text-muted-foreground"
              :style="colorOf(row)"
              aria-hidden="true"
            >
              <img
                v-if="rewardOf(row)?.imageUrl"
                :src="rewardOf(row)?.imageUrl ?? undefined"
                alt=""
                class="size-full object-cover"
              >
              <Gem v-else class="size-4" />
            </span>
            <div class="min-w-0 flex-1">
              <div class="flex items-baseline gap-2">
                <span class="min-w-0 truncate text-sm font-medium">{{ row.rewardTitle }}</span>
                <span data-redemption-cost class="ml-auto flex-none text-sm whitespace-nowrap text-muted-foreground tabular-nums">
                  {{ $t('dashboard.channelPoints.redemptions.cost', { count: Number(row.cost) }) }}
                </span>
              </div>
              <div class="flex min-w-0 items-center gap-1.5 text-sm text-muted-foreground">
                <UserName
                  class="min-w-0 truncate"
                  :user-id="row.userId"
                  :platform="row.platform"
                  :name="row.userDisplayName"
                  :color="row.userColor"
                />
                <span aria-hidden="true">{{ $t('dashboard.channelPoints.redemptions.separator') }}</span>
                <span data-redemption-when class="flex-none whitespace-nowrap">{{ when(row) }}</span>
              </div>
              <p v-if="row.userInput" class="mt-1 line-clamp-3 text-sm wrap-break-word" :title="row.userInput">
                {{ row.userInput }}
              </p>
            </div>
            <div v-if="canDecide" class="flex flex-none items-center gap-1.5">
              <Tooltip v-if="canReject">
                <TooltipTrigger as-child>
                  <Button
                    variant="ghost"
                    size="icon"
                    :aria-label="$t('dashboard.channelPoints.redemptions.rejectRow', { title: row.rewardTitle, name: row.userDisplayName })"
                    data-redemption-reject
                    @click="rejecting = [row.redemptionId]"
                  >
                    <Cross class="size-5" aria-hidden="true" />
                  </Button>
                </TooltipTrigger>
                <TooltipContent>{{ $t('dashboard.channelPoints.redemptions.reject') }}</TooltipContent>
              </Tooltip>
              <Tooltip v-if="canComplete">
                <TooltipTrigger as-child>
                  <Button
                    variant="ghost"
                    size="icon"
                    :aria-label="$t('dashboard.channelPoints.redemptions.completeRow', { title: row.rewardTitle, name: row.userDisplayName })"
                    data-redemption-complete
                    :loading="isCompleting(row.redemptionId)"
                    :disabled="decision.isPending.value"
                    @click="decide([row.redemptionId], 'fulfill')"
                  >
                    <Check class="size-5" aria-hidden="true" />
                  </Button>
                </TooltipTrigger>
                <TooltipContent>{{ $t('dashboard.channelPoints.redemptions.complete') }}</TooltipContent>
              </Tooltip>
            </div>
          </li>
        </ul>

      </div>
    </div>

    <template v-if="canDecide" #footer>
      <div class="ml-auto flex items-center gap-2">
        <Button
          v-if="canReject"
          variant="outline"
          size="sm"
          data-redemption-bulk-reject
          :disabled-reason="bulkIds.length === 0 ? $t('common.off.selectRows') : undefined"
          @click="rejecting = bulkIds"
        >
          <Cross aria-hidden="true" />
          {{ $t('dashboard.channelPoints.redemptions.rejectAll', { count: bulkIds.length }) }}
        </Button>
        <Button
          v-if="canComplete"
          size="sm"
          data-redemption-bulk-complete
          :loading="decision.isPending.value"
          :disabled-reason="bulkIds.length === 0 ? $t('common.off.selectRows') : undefined"
          @click="completing = bulkIds"
        >
          <CheckDouble aria-hidden="true" />
          {{ $t('dashboard.channelPoints.redemptions.completeAll', { count: bulkIds.length }) }}
        </Button>
      </div>
    </template>
  </PanelCard>

  <ConfirmDialog
    :open="rejecting.length > 0"
    :title="$t('dashboard.channelPoints.redemptions.rejectTitle', { count: rejecting.length })"
    :description="$t('dashboard.channelPoints.redemptions.rejectDescription')"
    :consequences="[$t('dashboard.channelPoints.redemptions.rejectRefund')]"
    :action="$t('dashboard.channelPoints.redemptions.rejectConfirm', { count: rejecting.length })"
    @update:open="rejectOpen"
    @confirm="confirmReject"
  />
  <ConfirmDialog
    :open="completing.length > 0"
    tone="default"
    :title="$t('dashboard.channelPoints.redemptions.completeTitle', { count: completing.length })"
    :description="$t('dashboard.channelPoints.redemptions.completeDescription')"
    :action="$t('dashboard.channelPoints.redemptions.completeAll', { count: completing.length })"
    @update:open="completeOpen"
    @confirm="confirmComplete"
  />
</template>
