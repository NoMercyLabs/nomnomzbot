<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The raid waves a moderator still has to look at, above the chat; nothing at all while there is none.
import { useLocalStorage } from '@vueuse/core';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import {
  useRaidWaves,
  useReleaseRaidWave,
  useReleaseRaidWaveMember,
  type RaidWave,
} from '@/api/raidWaves';
import InlineNotice from '@/components/layout/InlineNotice.vue';

import RaidWaveBanner from './RaidWaveBanner.vue';

const props = defineProps<{ channelId: string | null }>();

const { t } = useI18n();
const waves = useRaidWaves(() => props.channelId);
const releaseWave = useReleaseRaidWave(() => props.channelId);
const releaseMember = useReleaseRaidWaveMember(() => props.channelId);

const listOpen = useLocalStorage('nnz.chat.raidWaveAccounts', true);

// Per hidden wave, when its newest account was marked. A wave that grows after that comes back.
const hidden = useLocalStorage<Record<string, number>>('nnz.chat.hiddenRaidWaves', {});

function newestMark(wave: RaidWave): number {
  return wave.accounts.reduce(
    (newest, account) => Math.max(newest, Date.parse(account.markedAt)),
    0,
  );
}

const shown = computed(() =>
  (waves.data.value ?? []).filter((wave) => newestMark(wave) > (hidden.value[wave.id] ?? 0)));

function hide(wave: RaidWave): void {
  hidden.value = { ...hidden.value, [wave.id]: newestMark(wave) };
}

function releaseAll(wave: RaidWave): void {
  releaseWave.mutate(wave.id, {
    onSuccess: (count) => {
      toast.success(t('dashboard.chat.raidWave.released', { count }));
    },
  });
}

function isReleasingAll(wave: RaidWave): boolean {
  return releaseWave.isPending.value && releaseWave.variables.value === wave.id;
}

function releasingIdOf(wave: RaidWave): string | null {
  const member = releaseMember.variables.value;

  return releaseMember.isPending.value && member?.waveId === wave.id
    ? member.platformUserId
    : null;
}
</script>

<template>
  <InlineNotice
    v-if="waves.isError.value"
    tone="error"
    :error="waves.error.value"
    compact
    class="flex-none px-3"
    @retry="waves.refetch()"
  >
    {{ $t('dashboard.chat.raidWave.loadFailed') }}
  </InlineNotice>
  <!-- The list scrolls in its own room, so the chat stays in view during a raid. -->
  <div v-else-if="shown.length > 0" data-raid-waves class="max-h-[40dvh] flex-none overflow-y-auto">
    <RaidWaveBanner
      v-for="wave in shown"
      :key="wave.id"
      v-model:open="listOpen"
      :wave="wave"
      :releasing-all="isReleasingAll(wave)"
      :releasing-id="releasingIdOf(wave)"
      @release-all="releaseAll(wave)"
      @release="releaseMember.mutate({ waveId: wave.id, platformUserId: $event })"
      @hide="hide(wave)"
    />
  </div>
</template>
