<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The page behind an invite link (/invite/<code>). Anyone can read what the invite gives. A visitor who is
// not signed in gets one button that starts the Twitch sign-in with the invite; the bot redeems it on the
// channel that sign-in sets up. A signed-in streamer redeems it on their own channel from here.
import { useQuery } from '@tanstack/vue-query';
import { useEventListener } from '@vueuse/core';
import { computed, onMounted, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute } from 'vue-router';

import { restoreSession, useSignedIn } from '@/api/auth';
import { publicInviteQuery } from '@/api/billing';
import { signInUrl } from '@/api/signIn';
import PanelCard from '@/components/layout/PanelCard.vue';
import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { rememberInviteGift } from '@/composables/useInviteOutcome';

import PublicTaskShell from '../components/PublicTaskShell.vue';
import PublicWait from '../components/PublicWait.vue';
import TaskActions from '../components/TaskActions.vue';
import InviteRedeem from './components/InviteRedeem.vue';

const route = useRoute();
const { t } = useI18n();
const signedIn = useSignedIn();

const code = computed(() => String(route.params.code));
const invite = useQuery(computed(() => publicInviteQuery(code.value)));

// The page waits for the session check, so a signed-in streamer never sees the sign-in button first.
const sessionChecked = ref(false);

onMounted(async () => {
  await restoreSession();

  sessionChecked.value = true;
});

const pending = computed(() => invite.isPending.value || !sessionChecked.value);
const usable = computed(() => invite.data.value?.isUsable === true);
const failed = computed(() => !pending.value && invite.isError.value);
const cardState = computed<'error' | 'ready'>(() =>
  failed.value
    ? 'error'
    : 'ready');

// What the invite gives, in words: the tier and its length, or the founders badge when there is no tier.
const gift = computed<string>(() => {
  const found = invite.data.value;
  const tier = found?.tierDisplayName;

  if (!found || !tier)
    return t('site.invite.gift.badge');

  if (found.forever)
    return t('site.invite.gift.forever', { tier });

  return t('site.invite.gift.months', { tier, count: Number(found.months) });
});

const title = computed<string>(() => {
  if (pending.value || usable.value || invite.isError.value)
    return t('site.invite.title');

  return t('site.invite.unusable.title');
});

const description = computed<string | undefined>(() => {
  if (pending.value)
    return t('site.invite.loading');

  // A failed read is told by the card itself, with its Try again.
  if (failed.value)
    return undefined;

  return usable.value
    ? t('site.invite.gives', { gift: gift.value })
    : t('site.invite.unusable.body');
});

// The browser leaves for Twitch: the button shows the shared Spinner and stays disabled until the page is gone.
const leaving = ref(false);

useEventListener(window, 'pageshow', () => {
  leaving.value = false;
});

function signIn(): void {
  leaving.value = true;
  rememberInviteGift(gift.value);
  window.location.assign(signInUrl('twitch', '/app', 'broadcaster', { invite: code.value }));
}
</script>

<template>
  <PublicTaskShell :brand="$t('site.invite.brand')">
    <PanelCard
      :title="title"
      :description="description"
      heading="h1"
      tier="lead"
      pad
      :state="cardState"
      :error-text="$t('site.invite.failed')"
      class="w-full"
      :error="invite.error.value"
      @retry="invite.refetch()"
    >
      <PublicWait v-if="pending">{{ $t('site.invite.loading') }}</PublicWait>
      <template v-else-if="usable">
        <InviteRedeem v-if="signedIn" :code="code" :gift="gift" />
        <TaskActions v-else>
          <Button data-action="sign-in" :disabled="leaving" @click="signIn">
            <Spinner v-if="leaving" />
            <PlatformLogo v-else platform="twitch" mono />
            {{ $t('site.invite.signIn') }}
          </Button>
        </TaskActions>
      </template>
      <TaskActions v-else>
        <Button as-child>
          <RouterLink to="/" data-action="home">{{ $t('site.invite.home') }}</RouterLink>
        </Button>
      </TaskActions>

      <!-- After a failed read, Try again is the one action; the way home stays quiet beside it. -->
      <template v-if="failed" #footer>
        <Button variant="ghost" class="w-full" as-child>
          <RouterLink to="/" data-action="home">{{ $t('site.invite.home') }}</RouterLink>
        </Button>
      </template>
    </PanelCard>
  </PublicTaskShell>
</template>
