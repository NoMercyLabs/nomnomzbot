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
// was closed, or a restored channel waits for its accounts or its plan. It stays until the person has read it.
import { computed, ref, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute, useRouter } from 'vue-router';

import { signOut } from '@/api/auth';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { restoredChannel } from '@/composables/restoredChannel';
import { loadAccountNames, useAccountName } from '@/composables/useAccountName';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePaidPlanText } from '@/composables/usePaidPlanText';
import { useLiveRefused } from '@/realtime/hubStatus';
import { closedReason } from '@/router/closedAddress';
import { loginRoute } from '@/views/site/login/route';

const { t, locale } = useI18n();
const route = useRoute();
const router = useRouter();
const { lostPin, dismissLostPin } = useCurrentChannel();
const accountName = useAccountName();
const paidPlanText = usePaidPlanText();
const liveRefused = useLiveRefused();

// The refused session ends first: the sign-in page sends a person who still holds one straight back.
async function signInAgain(): Promise<void> {
  const returnTo = route.fullPath;

  await signOut();
  await router.push({ name: loginRoute.name, query: { return_to: returnTo } });
}

// The own bot has a title for a name, with a capital; inside a sentence it reads as a phrase.
function nameInSentence(id: string): string {
  return id === 'own_bot'
    ? t('frame.notice.ownBot')
    : accountName(id);
}

const accounts = computed(() => restoredChannel.value?.accountsToReconnect ?? []);
const names = computed(() =>
  new Intl.ListFormat(locale.value).format(accounts.value.map(nameInSentence)));

// The notice waits for the names, so it never shows an id first. When they do not load, it still shows.
const areNamesSettled = ref(false);

watchEffect(() => {
  if (accounts.value.length > 0) {
    void loadAccountNames()
      .catch(() => undefined)
      .finally(() => {
        areNamesSettled.value = true;
      });
  }
});

// A restore comes first: the channel it brought back is the one the lost pin was about.
const reason = computed(() => {
  if (accounts.value.length > 0)
    return areNamesSettled.value
      ? 'reconnect'
      : null;

  if (restoredChannel.value?.paidPlan)
    return 'restored';

  return lostPin.value
    ? 'lostPin'
    : closedReason.value;
});

function dismiss(): void {
  dismissLostPin();
  closedReason.value = null;
  restoredChannel.value = null;
}
</script>

<template>
  <!-- No dismiss: it stands for as long as the page does not follow what happens. -->
  <InlineNotice
    v-if="liveRefused"
    tone="warning"
    role="status"
    data-slot="frame-not-live"
    class="m-3"
  >
    <p class="m-0 text-balance">{{ t('frame.notice.notLive') }}</p>
    <template #action>
      <Button variant="outline" size="sm" data-slot="frame-sign-in-again" @click="signInAgain">
        {{ t('frame.notice.signInAgain') }}
      </Button>
    </template>
  </InlineNotice>
  <InlineNotice
    v-if="reason"
    tone="warning"
    role="status"
    data-slot="frame-notice"
    class="m-3"
  >
    <p class="m-0 text-balance">{{ t(`frame.notice.${reason}`, { names }) }}</p>
    <p v-if="restoredChannel?.paidPlan" data-paid-plan class="m-0 text-balance">
      {{ paidPlanText('restored', restoredChannel.paidPlan) }}
    </p>
    <template #action>
      <Button variant="outline" size="sm" data-slot="frame-notice-dismiss" @click="dismiss">
        {{ t('frame.notice.dismiss') }}
      </Button>
    </template>
  </InlineNotice>
</template>
