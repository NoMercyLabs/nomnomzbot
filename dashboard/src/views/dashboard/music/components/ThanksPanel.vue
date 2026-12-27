<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// "Thanks for the music": the viewers with the most song requests, all time, with a bar scaled to the leader.
import { computed } from 'vue';
import { RouterLink } from 'vue-router';

import ArrowRight from '~icons/nnz/arrow-right';

import { Button } from '@/components/ui/button';
import { useMusicTopRequesters, type TopRequester } from '@/api/music';
import PanelCard from '@/components/layout/PanelCard.vue';
import UserName from '@/components/layout/UserName.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { compareText, highestFirst } from '@/lib/order';
import { personKey, personOn } from '@/lib/person';

const { channelId } = useCurrentChannel();

const query = useMusicTopRequesters(channelId);
const state = usePanelState(
  query,
  (rows: TopRequester[]): boolean => rows.length === 0,
);
// A leaderboard: the most requests first, equal counts by name A to Z.
const ranked = computed<TopRequester[]>(() =>
  [...(query.data.value ?? [])].sort(
    (left, right) =>
      highestFirst<TopRequester>((item) => Number(item.count))(left, right) ||
      compareText(left.displayName, right.displayName),
  ),
);
const leader = computed<number>(() => Number(ranked.value[0]?.count ?? 1));

function share(count: number | string): string {
  return `${Math.round((Number(count) / leader.value) * 100)}%`;
}

function songs(count: number | string): number {
  return Number(count);
}
</script>

<template>
  <PanelCard
    :title="$t('dashboard.music.thanks.title')"
    :description="$t('dashboard.music.thanks.subtitle')"
    :state="state"
    pad
    :empty-text="$t('dashboard.music.thanks.empty')"
    :error-text="$t('dashboard.music.thanks.error')"
    :error="query.error.value"
    @retry="query.refetch()"
  >
    <ul class="flex flex-col gap-3">
      <li
        v-for="(item, index) in ranked"
        :key="personKey(personOn(item.platform, item.userId))"
        data-top-requester
        class="flex items-center gap-3 text-sm"
      >
        <span class="min-w-0 flex-1">
          <span class="font-medium mr-1">
            {{ '#' + (index + 1) }}
          </span>
          <UserName
            :user-id="item.userId"
            :platform="item.platform"
            :name="item.displayName"
            :color="item.color"
          />
          <span class="mt-1 block h-1.5 rounded-full bg-muted">
            <span
              data-bar
              class="block h-full rounded-full bg-primary"
              :style="{ width: share(item.count) }"
            />
          </span>
        </span>
        <span class="flex-none text-xs text-muted-foreground">
          {{ $t('dashboard.music.thanks.songs', { count: songs(item.count) }) }}
        </span>
      </li>
    </ul>
    <template #actions>
      <Button as-child variant="ghost" size="sm" class="ml-auto">
        <RouterLink to="/app/people">
          {{ $t('dashboard.music.thanks.openPeople') }}
          <ArrowRight class="size-4" aria-hidden="true" />
        </RouterLink>
      </Button>
    </template>
  </PanelCard>
</template>
