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
import { computed, ref, watchEffect } from 'vue';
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

// The own bot has a title for a name, with a capital; inside a sentence it reads as a phrase.
function nameInSentence(id: string): string {
  return id === 'own_bot'
    ? t('frame.notice.ownBot')
    : accountName(id);
}

const names = computed(() =>
  new Intl.ListFormat(locale.value).format(accountsToReconnect.value.map(nameInSentence)));

// The notice waits for the names, so it never shows an id first. When they do not load, it still shows.
const areNamesSettled = ref(false);

watchEffect(() => {
  if (accountsToReconnect.value.length > 0) {
    void loadAccountNames()
      .catch(() => undefined)
      .finally(() => {
        areNamesSettled.value = true;
      });
  }
});

// A restore comes first: the channel it brought back is the one the lost pin was about.
const reason = computed(() => {
  if (accountsToReconnect.value.length > 0)
    return areNamesSettled.value
      ? 'reconnect'
      : null;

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
    class="m-3"
  >
    <p class="m-0 text-balance">{{ t(`frame.notice.${reason}`, { names }) }}</p>
    <template #action>
      <Button variant="outline" size="sm" data-slot="frame-notice-dismiss" @click="dismiss">
        {{ t('frame.notice.dismiss') }}
      </Button>
    </template>
  </InlineNotice>
</template>
