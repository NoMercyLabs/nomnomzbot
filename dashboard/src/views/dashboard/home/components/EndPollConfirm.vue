<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The question before a running poll ends early. The poll dialog and the Polls page both ask it.
import { useI18n } from 'vue-i18n';

import { isPollRunning, useEndPoll, type Poll } from '@/api/liveOps';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const props = defineProps<{ poll: Poll | null }>();

const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const end = useEndPoll(channelId);

function confirm(): void {
  open.value = false;

  // The poll can run out by itself while the question is open.
  if (props.poll !== null && isPollRunning(props.poll)) {
    end.mutate(props.poll.id);
  }
}
</script>

<template>
  <ConfirmDialog
    v-model:open="open"
    :title="t('dashboard.home.quick.pollEndTitle')"
    :description="poll?.title"
    :consequences="[
      t('dashboard.home.quick.pollEndStops'),
      t('dashboard.home.quick.pollEndResult'),
      t('dashboard.home.quick.pollEndFinal'),
    ]"
    :action="t('dashboard.home.quick.pollEnd')"
    @confirm="confirm"
  />
</template>
