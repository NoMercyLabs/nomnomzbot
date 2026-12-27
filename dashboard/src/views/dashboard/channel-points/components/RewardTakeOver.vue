<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A reward another app made: take it over as a bot reward. Twitch keeps names unique, so the streamer first
// renames or deletes the original there, and then finishes here.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import { useTakeOverReward, type Reward } from '@/api/rewards';
import { Button } from '@/components/ui/button';
import { toastError } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';

const props = defineProps<{ reward: Reward }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const takeOver = useTakeOverReward(channelId);
const allowed = computed<boolean>(() => can('reward:sync'));

// A parked take-over is not a failure to report: the text above the button then says what to do.
function start(): void {
  takeOver.mutate(props.reward.id, {
    onError: (error) => {
      if (error instanceof ApiError && error.serverCode === 'MIGRATION_PENDING_EXTERNAL_REMOVAL') return;

      toastError(errorText(error, t));
    },
  });
}
</script>

<template>
  <div class="flex flex-col items-start gap-2" data-reward-take-over>
    <p v-if="reward.isMigrationPending" data-reward-take-over-pending class="text-sm">
      {{ $t('dashboard.channelPoints.takeOver.pending', { title: props.reward.title }) }}
    </p>
    <p v-else class="text-sm text-muted-foreground">
      {{ $t('dashboard.channelPoints.takeOver.hint') }}
    </p>
    <Button
      v-if="allowed"
      type="button"
      size="sm"
      data-reward-take-over-button
      :disabled="takeOver.isPending.value"
      @click="start"
    >
      {{ $t(reward.isMigrationPending
        ? 'dashboard.channelPoints.takeOver.finish'
        : 'dashboard.channelPoints.takeOver.start') }}
    </Button>
  </div>
</template>
