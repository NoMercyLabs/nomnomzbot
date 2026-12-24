<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one line that says why the frame is not showing what was asked for: the saved channel is gone, an address
// was closed, or a restored channel waits for its accounts. It stays until the person has read it.
import { computed, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { accountsToReconnect } from '@/composables/accountsToReconnect';
import { loadAccountNames, useAccountName } from '@/composables/useAccountName';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { closedReason } from '@/router/closedAddress';

const { t, locale } = useI18n();
const { lostPin, dismissLostPin } = useCurrentChannel();
const accountName = useAccountName();

const names = computed(() =>
  new Intl.ListFormat(locale.value).format(accountsToReconnect.value.map(accountName)));

watchEffect(() => {
  if (accountsToReconnect.value.length > 0) {
    void loadAccountNames();
  }
});

// A restore comes first: the channel it brought back is the one the lost pin was about.
const reason = computed(() => {
  if (accountsToReconnect.value.length > 0)
    return 'reconnect';

  return lostPin.value
    ? 'lostPin'
    : closedReason.value;
});

function dismiss(): void {
  dismissLostPin();
  closedReason.value = null;
  accountsToReconnect.value = [];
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
    <span class="min-w-0 flex-1">{{ t(`frame.notice.${reason}`, { names }) }}</span>
    <Button variant="outline" size="sm" data-slot="frame-notice-dismiss" @click="dismiss">
      {{ t('frame.notice.dismiss') }}
    </Button>
  </InlineNotice>
</template>
