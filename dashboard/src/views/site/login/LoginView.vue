<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useQuery } from '@tanstack/vue-query';
import { useIntervalFn } from '@vueuse/core';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute, useRouter } from 'vue-router';

import { activeBot } from '@/api/activeBot';
import { providersQuery, RateLimitedError, type LoginProvider } from '@/api/signIn';
import EmptyState from '@/components/layout/EmptyState.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import PlatformLogo from '@/components/layout/PlatformLogo.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useBackLayer } from '@/composables/useBackCloses';
import { officialOrigin } from '@/lib/botAddress';
import { returnPath } from '@/router/guard';

import BotChooser from './components/BotChooser.vue';
import DeviceCodePanel from './components/DeviceCodePanel.vue';
import PlatformButtons from './components/PlatformButtons.vue';
import RefusalNotice from './components/RefusalNotice.vue';
import { isPlainReturn, welcomePath } from './returnAddress';
import { returnPlace } from './returnPlace';
import { refusalOf, rememberedStart, useSignInStart, type SignInAsk } from './signInStart';
import ConsentNotice from '../components/ConsentNotice.vue';
import PublicTaskShell from '../components/PublicTaskShell.vue';
import PublicWait from '../components/PublicWait.vue';
import QuietLink from '../components/QuietLink.vue';
import TaskActions from '../components/TaskActions.vue';

const route = useRoute();
const router = useRouter();
const { t, locale } = useI18n();
const {
  codeOnly,
  leaving,
  otherBot,
  remember,
  start,
} = useSignInStart();
const providers = useQuery(providersQuery);
const mode = ref<'options' | 'device' | 'bots'>('options');

// The bot list and the code sign-in replace the options in place, so each takes a history step; Back returns to
// the options like their own back buttons.
useBackLayer(computed(() =>
  mode.value !== 'options'), () => {
  mode.value = 'options';
});

const botHost = computed(() => new URL(activeBot.value).host);
const botDetail = computed<string>(() =>
  activeBot.value === officialOrigin
    ? 'site.login.official'
    : 'site.login.used');

// A 429 is "not now", so the page counts the wait down and enables the retry at 0.
const waitSeconds = ref(0);
const { pause, resume } = useIntervalFn(
  () => {
    waitSeconds.value = Math.max(waitSeconds.value - 1, 0);

    if (waitSeconds.value === 0) {
      pause();
    }
  },
  1000,
  { immediate: false },
);

watch(
  () => providers.error.value,
  (error) => {
    if (!(error instanceof RateLimitedError)) return;

    waitSeconds.value = error.retryAfterSeconds;
    resume();
  },
  { immediate: true },
);

const problemLine = computed<string>(() => {
  if (providers.error.value instanceof RateLimitedError)
    return t('site.login.rateLimited', { count: waitSeconds.value });

  return t(providers.isError.value
    ? 'site.login.unreachable'
    : 'site.login.noProviders');
});

// What the sign-in is for: the address says it. After a refusal the address is bare, so the tab says it.
const before = refusalOf(route.query.error) === null
  ? null
  : rememberedStart();
const target = computed(() => returnPath(route.query.return_to ?? before?.returnTo));
const toWelcome = computed(() => isPlainReturn(target.value));
const ask = computed(() => ({
  returnTo: toWelcome.value
    ? welcomePath
    : target.value,
  role: (route.query.role ?? before?.role) === 'broadcaster'
    ? 'broadcaster'
    : 'person',
}) as const satisfies SignInAsk);

// Undefined for a page without a name a person knows: an address in the line would tell them nothing.
const returnLine = computed<string | undefined>(() => {
  const route = router.resolve(target.value);
  const place = returnPlace(route);

  return place === null
    ? undefined
    : t(`site.login.returnTo.${place}`, { channel: String(route.params.channel ?? '') });
});

const heading = computed(() => {
  if (ask.value.role === 'broadcaster')
    return { title: t('site.login.streamerTitle'), subtitle: t('site.login.streamerSubtitle') } as const satisfies { title: string; subtitle?: string };

  if (toWelcome.value)
    return { title: t('site.login.title'), subtitle: t('site.login.subtitle') } as const satisfies { title: string; subtitle?: string };

  return { title: t('site.login.returnTitle'), subtitle: returnLine.value } as const satisfies { title: string; subtitle?: string };
});

const enabled = computed<LoginProvider[]>(() =>
  (providers.data.value ?? []).filter((p) => p.enabled),
);
const switchedOff = computed<string[]>(() =>
  (providers.data.value ?? []).filter((p) => !p.enabled).map((p) => p.displayName),
);
const switchedOffLine = computed<string>(() =>
  t('site.login.switchedOff', {
    providers: new Intl.ListFormat(locale.value).format(switchedOff.value),
    count: switchedOff.value.length,
  }),
);
// A code is a second way to sign in, not a second provider: one link for all of them, and the
// provider question comes only when more than one offers a code.
const codeProviders = computed(() => enabled.value.filter((p) => p.flows.includes('device_code')));
const deviceProvider = ref<LoginProvider | null>(null);

const shown = computed(() =>
  codeOnly.value
    ? codeProviders.value
    : enabled.value);
const codeLinkShown = computed(() => !codeOnly.value && codeProviders.value.length > 0);

function showCode(provider: LoginProvider): void {
  deviceProvider.value = provider;
  mode.value = 'device';
}

function pickCode(provider: LoginProvider): void {
  remember(provider, ask.value);
  showCode(provider);
}

function useCode(): void {
  const [only, ...others] = codeProviders.value;

  if (only && others.length === 0) {
    pickCode(only);

    return;
  }

  deviceProvider.value = null;
  mode.value = 'device';
}

function signIn(provider: LoginProvider): void {
  if (start(provider, ask.value) === 'code') {
    showCode(provider);
  }
}

function goOn(): void {
  void router.replace(ask.value.returnTo);
}
</script>

<template>
  <!-- The shadcn sign-in block: the brand, then the card, then the terms under it. -->
  <PublicTaskShell :brand="$t('site.login.brand')" align="upper">
    <BotChooser v-if="mode === 'bots'" class="w-full" @back="mode = 'options'" />
    <PanelCard
      v-else
      :title="heading.title"
      :description="heading.subtitle"
      heading="h1"
      tier="lead"
      pad
      class="w-full"
    >
      <div class="flex flex-col gap-4">
        <RowGroup v-if="otherBot">
          <SummaryRow :title="botHost" :detail="$t(botDetail)">
            <template #end>
              <Button
                v-if="mode === 'options'"
                variant="outline"
                size="sm"
                :disabled="leaving !== null"
                @click="mode = 'bots'"
              >
                {{ $t('site.login.change') }}
              </Button>
            </template>
          </SummaryRow>
        </RowGroup>

        <RefusalNotice v-if="mode === 'options'" :providers="providers.data.value ?? []" />

        <DeviceCodePanel
          v-if="mode === 'device' && deviceProvider"
          :provider="deviceProvider"
          :role="ask.role"
          @approved="goOn"
          @cancel="mode = 'options'"
        />
        <TaskActions v-else-if="mode === 'device'">
          <p class="text-sm">{{ $t('site.login.codeChoose') }}</p>
          <Button
            v-for="provider in codeProviders"
            :key="provider.key"
            variant="outline"
            @click="pickCode(provider)"
          >
            <PlatformLogo :platform="provider.key" />
            {{ $t('site.login.codeWith', { provider: provider.displayName }) }}
          </Button>
          <Button variant="ghost" @click="mode = 'options'">{{
            $t('site.login.device.back')
          }}</Button>
        </TaskActions>
        <PublicWait v-else-if="providers.isPending.value">
          {{ $t('site.login.loading') }}
        </PublicWait>
        <div v-else-if="providers.isError.value || shown.length === 0" class="flex flex-col gap-3">
          <InlineNotice v-if="providers.isError.value" tone="error" compact>{{ problemLine }}</InlineNotice>
          <EmptyState v-else bare :description="problemLine" />
          <Button
            variant="outline"
            class="w-full"
            :disabled="waitSeconds > 0"
            :loading="providers.isFetching.value"
            @click="providers.refetch()"
          >{{
            $t('site.login.retry')
          }}</Button>
        </div>
        <TaskActions v-else>
          <p v-if="codeOnly" class="text-sm text-balance text-muted-foreground">
            {{
              otherBot
                ? $t('site.login.codeOnly', { host: botHost })
                : $t('site.login.codeInsecure')
            }}
          </p>
          <PlatformButtons :providers="shown" :leaving="leaving" @pick="signIn" />
        </TaskActions>

        <div
          v-if="mode === 'options' && (codeLinkShown || !otherBot)"
          class="flex flex-wrap justify-center gap-x-6 gap-y-1"
        >
          <QuietLink v-if="codeLinkShown" :disabled="leaving !== null" @click="useCode">{{
            $t('site.login.useCode')
          }}</QuietLink>
          <QuietLink v-if="!otherBot" :disabled="leaving !== null" @click="mode = 'bots'">{{
            $t('site.login.ownBot')
          }}</QuietLink>
        </div>
      </div>
      <template v-if="mode === 'options' && enabled.length > 0 && switchedOff.length > 0" #footer>
        <p class="text-sm text-muted-foreground">{{ switchedOffLine }}</p>
      </template>
    </PanelCard>
    <template #below>
      <ConsentNotice />
    </template>
  </PublicTaskShell>
</template>
