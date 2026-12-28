<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one way to sync with Twitch. A sync also makes the rewards that are only saved here, so while there are
// any, the button says how many it will make: nothing appears on Twitch without that click.
import { computed } from 'vue';

import { useRewards, useSyncRewards } from '@/api/rewards';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const { can } = useCan();
const { channelId } = useCurrentChannel();
const rewards = useRewards(channelId);
const sync = useSyncRewards(channelId);

const waiting = computed<number>(() =>
  (rewards.data.value ?? []).filter((reward) =>
    reward.isManageable && !reward.isOnTwitch).length);
</script>

<template>
  <InlineNotice
    v-if="can('reward:sync') && waiting > 0"
    class="mx-6 mt-4 max-md:mx-4"
    tone="info"
    data-reward-sync-waiting
  >
    <span class="min-w-0 flex-1 basis-60">
      {{ $t('dashboard.channelPoints.sync.waiting', { count: waiting }) }}
    </span>
    <Button size="sm" data-reward-sync :loading="sync.isPending.value" @click="sync.mutate(undefined)">
      {{ $t('dashboard.channelPoints.sync.create', { count: waiting }) }}
    </Button>
  </InlineNotice>
  <div v-else-if="can('reward:sync')" class="flex justify-end px-6 pt-4 max-md:px-4">
    <Button
      variant="outline"
      size="sm"
      data-reward-sync
      :loading="sync.isPending.value"
      @click="sync.mutate(undefined)"
    >
      {{ $t('dashboard.channelPoints.sync.button') }}
    </Button>
  </div>
</template>
