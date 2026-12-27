<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The question before an open prediction locks. The prediction dialog and the Polls page both ask it.
import { useI18n } from 'vue-i18n';

import { useLockPrediction, type Prediction } from '@/api/liveOps';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const props = defineProps<{ prediction: Prediction | null }>();

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const lock = useLockPrediction(channelId);

function confirm(): void {
  open.value = false;

  // Twitch locks it by itself when its time is up, also while the question is open.
  if (props.prediction?.status.toUpperCase() === 'ACTIVE') {
    lock.mutate(props.prediction.id);
  }
}
</script>

<template>
  <ConfirmDialog
    v-model:open="open"
    tone="default"
    :title="t('dashboard.home.quick.predictionLockTitle')"
    :description="prediction?.title"
    :consequences="[
      t('dashboard.home.quick.predictionLockStops'),
      t('dashboard.home.quick.predictionLockHolds'),
      t('dashboard.home.quick.predictionLockFinal'),
    ]"
    :action="t('dashboard.home.quick.predictionLock')"
    @confirm="confirm"
  />
</template>
