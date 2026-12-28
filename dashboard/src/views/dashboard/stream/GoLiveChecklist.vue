<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The checks before a stream starts. A check that cannot run says so; it never shows a guess.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBotStatus } from '@/api/home';
import { useRewardAvailability, useRewards } from '@/api/rewards';
import { useShieldMode } from '@/api/shield';
import { useStreamInfo, type StreamInfo } from '@/api/stream';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useChannelIdWhen } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';

type Check = {
  key: string;
  tone: 'ok' | 'bad' | 'off';
  label: string;
};

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const infoQuery = useStreamInfo(channelId);
const botQuery = useBotStatus(useChannelIdWhen('channelbot:read'));
const rewardsQuery = useRewards(channelId);
const availabilityQuery = useRewardAvailability(channelId);
const shieldQuery = useShieldMode(channelId);

const state = usePanelState(infoQuery, (info: StreamInfo | null) =>
  info === null);

function unchecked(key: string, what: string) {
  return {
    key,
    tone: 'off',
    label: t('dashboard.stream.checklist.couldNotCheck', {
      what: t(`dashboard.stream.checklist.what.${what}`),
    }),
  } as const satisfies Check;
}

const checks = computed<Check[]>(() => {
  const list: Check[] = [];
  const info: StreamInfo | null = infoQuery.data.value ?? null;

  if (info !== null) {
    const set: boolean = (info.title ?? '').trim() !== '' && (info.gameName ?? '').trim() !== '';

    list.push({
      key: 'title',
      tone: set
        ? 'ok'
        : 'bad',
      label: t(
        set
          ? 'dashboard.stream.checklist.titleSet'
          : 'dashboard.stream.checklist.titleMissing',
      ),
    });

    const tagCount = info.tags?.length ?? 0;

    list.push({
      key: 'tags',
      tone: tagCount > 0
        ? 'ok'
        : 'off',
      label: t('dashboard.stream.checklist.tagsAdded', { count: tagCount }),
    });
  }

  if (botQuery.isError.value) {
    list.push(unchecked('bot', 'bot'));
  } else if (botQuery.data.value !== undefined) {
    const inChat = botQuery.data.value?.connected === true;

    list.push({
      key: 'bot',
      tone: inChat
        ? 'ok'
        : 'bad',
      label: t(inChat
        ? 'dashboard.stream.checklist.botIn'
        : 'dashboard.stream.checklist.botOut'),
    });
  }

  if (rewardsQuery.isError.value) {
    list.push(unchecked('rewards', 'rewards'));
  } else if (availabilityQuery.data.value?.channelPointsAvailable === false) {
    list.push({
      key: 'rewards',
      tone: 'off',
      label: t('dashboard.stream.checklist.rewardsUnavailable'),
    });
  } else if (rewardsQuery.data.value !== undefined) {
    const rewards = rewardsQuery.data.value;
    const off = rewards.filter((reward) => !reward.isEnabled || reward.isPaused);
    const counts = { n: rewards.length - off.length, m: rewards.length } as const satisfies {
      n: number;
      m: number;
    };

    const titles = off.map((reward) => reward.title).join(', ');
    let text = 'rewardsAllOn';

    // Up to three names fit; a longer list is only counted.
    if (off.length > 3) {
      text = 'rewardsOffMany';
    } else if (off.length > 0) {
      text = 'rewardsOff';
    }

    // A reward switched off is the streamer's choice, so it gets the neutral dot, in one row.
    list.push({
      key: 'rewards',
      tone: off.length === 0
        ? 'ok'
        : 'off',
      label: t(`dashboard.stream.checklist.${text}`, {
        ...counts,
        off: off.length,
        titles,
      }),
    });
  }

  if (shieldQuery.isError.value) {
    list.push(unchecked('shield', 'shield'));
  } else if (shieldQuery.data.value !== undefined) {
    const shielded = shieldQuery.data.value;

    list.push({
      key: 'shield',
      tone: shielded
        ? 'bad'
        : 'ok',
      label: t(
        shielded
          ? 'dashboard.stream.checklist.shieldOn'
          : 'dashboard.stream.checklist.shieldOff',
      ),
    });
  }

  return list;
});
</script>

<template>
  <PanelCard
    :title="t('dashboard.stream.checklist.title')"
    tier="quiet"
    :state="state"
    :error-text="t('dashboard.stream.info.error')"
    :error="infoQuery.error.value"
    @retry="infoQuery.refetch()"
  >
    <RowGroup>
      <div
        v-for="check in checks"
        :key="check.key"
        :data-check="check.key"
        class="flex min-h-11 items-center px-(--row-pad-x) py-2"
      >
        <StatusBadge :tone="check.tone" :label="check.label" class="min-w-0 whitespace-normal!" />
      </div>
    </RowGroup>
  </PanelCard>
</template>
