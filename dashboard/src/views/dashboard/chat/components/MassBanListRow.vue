<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One mass ban list: when and by whom, what is still in force, what the platform refused, and the way back.
import { computed, ref } from 'vue';

import DateTime from '@/components/layout/DateTime.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';

import type { MassBanList, MassBanListState } from '../massBanLists';

const props = defineProps<{
  list: MassBanList;
  // The bot takes a list back only for the moderator who started it.
  isOwn: boolean;
  // Display names by Twitch id, for the accounts the page knows.
  names: ReadonlyMap<string, string>;
}>();

defineEmits<{ takeBack: [] }>();

// A list can hold a thousand accounts in many channels, so the refusals open in steps.
const firstRefusals = 5;
const moreRefusals = 20;

const stateTone = {
  takingBack: 'attention',
  takeBackFailed: 'bad',
  takenBack: 'off',
  standing: 'ok',
  nothingHeld: 'off',
} as const satisfies Record<MassBanListState, StatusTone>;

const shown = ref(firstRefusals);
const refusals = computed(() => props.list.refusals.slice(0, shown.value));
const remaining = computed(() => props.list.refusals.length - refusals.value.length);
const canGoBack = computed(() =>
  props.list.state === 'standing' || props.list.state === 'takeBackFailed');
</script>

<template>
  <li :data-mass-ban-list="list.batchId" :data-state="list.state" class="grid gap-2 py-3">
    <div class="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
      <DateTime :value="list.requestedAt" class="text-sm font-medium" />
      <StatusBadge
        :tone="stateTone[list.state]"
        :label="$t(`dashboard.chat.modTools.massBanLists.state.${list.state}`)"
      />
    </div>
    <div class="grid gap-0.5 text-xs text-muted-foreground">
      <p class="wrap-anywhere">
        {{ $t('dashboard.chat.modTools.massBanLists.startedBy', { name: list.requestedBy }) }}
      </p>
      <p class="wrap-anywhere">
        {{ $t('dashboard.chat.modTools.massBanLists.channels', { names: list.channels.join(', ') }) }}
      </p>
      <p>
        {{ $t('dashboard.chat.modTools.massBanLists.held', { held: $n(list.held), total: $n(list.total) }) }}
      </p>
      <p v-if="list.waiting > 0">
        {{ $t('dashboard.chat.modTools.massBanLists.waiting', { waiting: $n(list.waiting) }) }}
      </p>
    </div>
    <div v-if="refusals.length > 0" class="grid gap-1">
      <h4 class="text-xs font-medium">
        {{ $t('dashboard.chat.modTools.massBanLists.refusals') }}
      </h4>
      <ul class="grid gap-2">
        <li
          v-for="refusal in refusals"
          :key="refusal.key"
          :data-mass-ban-refusal="refusal.account"
          class="grid gap-0.5 text-xs"
        >
          <span class="wrap-anywhere">
            {{ $t(`dashboard.chat.modTools.massBanLists.refused.${refusal.refused}`, {
              account: names.get(refusal.account) ?? refusal.account,
              channel: refusal.channel,
            }) }}
          </span>
          <span class="wrap-anywhere text-muted-foreground">
            {{ refusal.reason ?? $t('dashboard.chat.modTools.massBanLists.noReason') }}
          </span>
        </li>
      </ul>
      <ShowMoreFooter v-if="remaining > 0" :remaining="remaining" @more="shown += moreRefusals" />
    </div>
    <template v-if="canGoBack">
      <Button
        v-if="isOwn"
        data-take-back
        variant="outline"
        size="sm"
        class="justify-self-start"
        @click="$emit('takeBack')"
      >
        {{ list.state === 'takeBackFailed'
          ? $t('dashboard.chat.modTools.massBanLists.tryAgain')
          : $t('dashboard.chat.modTools.massBanLists.takeBack') }}
      </Button>
      <p v-else class="text-xs text-muted-foreground">
        {{ $t('dashboard.chat.modTools.massBanLists.onlyStarter', { name: list.requestedBy }) }}
      </p>
    </template>
  </li>
</template>
