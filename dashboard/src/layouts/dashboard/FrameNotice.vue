<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one line that says why the frame is not showing what was asked for: the saved channel is gone, or an
// address was closed. It stays until the person has read it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { closedReason } from '@/router/closedAddress';

const { t } = useI18n();
const { lostPin, dismissLostPin } = useCurrentChannel();

const reason = computed(() =>
  lostPin.value
    ? 'lostPin'
    : closedReason.value);

function dismiss(): void {
  dismissLostPin();
  closedReason.value = null;
}
</script>

<template>
  <InlineNotice
    v-if="reason"
    tone="warning"
    role="status"
    data-slot="frame-notice"
    class="m-3 flex flex-wrap items-center gap-2"
  >
    <span class="min-w-0 flex-1">{{ t(`frame.notice.${reason}`) }}</span>
    <Button variant="outline" size="sm" data-slot="frame-notice-dismiss" @click="dismiss">
      {{ t('frame.notice.dismiss') }}
    </Button>
  </InlineNotice>
</template>
