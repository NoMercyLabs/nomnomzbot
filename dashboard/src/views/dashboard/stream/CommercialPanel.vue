<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Runs an ad break on Twitch. The length is one of the lengths Twitch allows; Run is the one action here.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useIsNotAffiliate } from '@/api/rewards';
import { useStartCommercial } from '@/api/schedule';
import { useStreamInfo } from '@/api/stream';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

// The lengths Twitch accepts, in seconds.
const LENGTHS = [30, 60, 90, 120, 150, 180] as const satisfies readonly number[];

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const start = useStartCommercial(channelId);

const lengthSeconds = ref<number>(LENGTHS[0]);
const info = useStreamInfo(channelId);
const notAffiliate = useIsNotAffiliate(channelId);
// Twitch refuses an ad from these channels, so the button says why before it is pressed.
const blocked = computed<string | null>(() => {
  if (notAffiliate.value)
    return t('dashboard.stream.ads.notAffiliate');

  if (info.data.value?.isLive === false)
    return t('dashboard.stream.ads.offline');

  return null;
});

function run(): void {
  start.mutate(lengthSeconds.value);
}
</script>

<template>
  <PanelCard
    v-if="can('live-ops:ads:write')"
    pad
    :title="t('dashboard.stream.ads.title')"
    :description="t('dashboard.stream.ads.description')"
  >
    <div class="flex flex-col gap-4">
      <div role="group" :aria-label="t('dashboard.stream.ads.lengthSeconds')" class="flex flex-wrap gap-2">
        <Button
          v-for="seconds in LENGTHS"
          :key="seconds"
          :variant="lengthSeconds === seconds ? 'secondary' : 'outline'"
          :aria-pressed="lengthSeconds === seconds"
          data-commercial-length
          @click="lengthSeconds = seconds"
        >
          {{ t('dashboard.stream.ads.seconds', { seconds }) }}
        </Button>
      </div>
      <p v-if="start.isSuccess.value" class="text-sm text-muted-foreground" role="status">
        {{ start.data.value?.message || t('dashboard.stream.ads.started') }}
      </p>
      <p v-if="blocked" id="commercial-blocked" class="text-sm text-muted-foreground">
        {{ blocked }}
      </p>
      <div class="flex justify-end">
        <Button
          data-commercial-run
          :disabled="blocked !== null"
          :loading="start.isPending.value"
          :aria-describedby="blocked
            ? 'commercial-blocked'
            : undefined"
          @click="run"
        >
          {{ t('dashboard.stream.ads.run') }}
        </Button>
      </div>
    </div>
  </PanelCard>
</template>
