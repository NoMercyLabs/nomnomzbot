<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Where a plain sign-in lands. A person the bot knows goes on at once; a new person chooses once what they want.
import { useQuery } from '@tanstack/vue-query';
import { computed, ref, shallowRef, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute, useRouter } from 'vue-router';

import {
  arrivalQuery,
  channelRefusalOf,
  createOwnChannel,
  forgetChannelLists,
  needsStreamerPermissions,
  saveArrivalIntent,
  type Arrival,
} from '@/api/arrival';
import { signOut, takeOAuthLanding } from '@/api/auth';
import { ApiError } from '@/api/errors';
import { providersQuery, type LoginProvider } from '@/api/signIn';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { useBackLayer } from '@/composables/useBackCloses';
import { focusQuietly } from '@/lib/focusReturn';

import HelpModerate from './components/HelpModerate.vue';
import PublicTaskShell from '../components/PublicTaskShell.vue';
import PublicWait from '../components/PublicWait.vue';
import QuietLink from '../components/QuietLink.vue';
import TaskActions from '../components/TaskActions.vue';
import DeviceCodePanel from '../login/components/DeviceCodePanel.vue';
import PlatformButtons from '../login/components/PlatformButtons.vue';
import RefusalNotice from '../login/components/RefusalNotice.vue';
import { isPlainReturn, welcomePath } from '../login/returnAddress';
import { refusalOf, takeStart, useSignInStart, type SignInAsk } from '../login/signInStart';

const dashboardPath = '/app';
const lookAgainMs: number = 5000;

const route = useRoute();
const router = useRouter();
const { t } = useI18n();
const { leaving, needsCode, start } = useSignInStart();
const before = takeStart();

// The landing ends here. Kept, it would make /app skip the step that finds a channel.
takeOAuthLanding();

const mode = ref<'choices' | 'moderate' | 'platforms' | 'code'>('choices');

useBackLayer(computed(() => mode.value !== 'choices'), () => {
  mode.value = 'choices';
});

const providers = useQuery(providersQuery);
const arrival = useQuery({
  ...arrivalQuery,
  refetchInterval: computed(() =>
    mode.value === 'moderate'
      ? lookAgainMs
      : false),
});
const person = computed<Arrival | undefined>(() => arrival.data.value);

const allProviders = computed<LoginProvider[]>(() => providers.data.value ?? []);
const platformName = computed<string>(() =>
  allProviders.value.find((provider) => provider.key === person.value?.platform)?.displayName ??
  t('site.login.thePlatform'));
// Joining two sign-ins works only through the browser, so a platform with only a code is left out.
const otherProviders = computed<LoginProvider[]>(() =>
  allProviders.value.filter((provider) =>
    provider.enabled && provider.key !== person.value?.platform && !needsCode(provider)));

const refusal = computed(() => refusalOf(route.query.error));
const goOnPath = before && !isPlainReturn(before.returnTo)
  ? before.returnTo
  : dashboardPath;
const wantedChannel = before?.role === 'broadcaster';

// False until the first answer says that the person stays here.
const stays = ref(false);
const busy = ref<'set-up' | 'watch' | 'sign-out' | null>(null);
const problem = ref<'failed' | 'noPermissions' | 'twoAccounts' | 'channelDeleted' | null>(null);
// What a 'failed' step threw, so the notice can say why.
const failure = shallowRef<Error | null>(null);
const locked = computed(() => busy.value !== null || leaving.value !== null);

const choicesShown = computed(() =>
  refusal.value === null ||
  person.value?.known !== true ||
  (wantedChannel && !person.value.ownChannelId));
const goOnShown = computed(() => person.value?.known === true || goOnPath !== dashboardPath);

async function goTo(path: string): Promise<void> {
  await router.replace(path);
}

// One step at a time: a second press while one runs starts nothing.
async function run(step: 'set-up' | 'watch', work: () => Promise<void>): Promise<void> {
  if (locked.value) return;

  busy.value = step;
  problem.value = null;

  try {
    await work();
  } catch (error) {
    problem.value = 'failed';

    failure.value = error instanceof Error
      ? error
      : null;
  } finally {
    busy.value = null;
  }
}

const codeProvider = ref<LoginProvider | null>(null);

function signIn(provider: LoginProvider, ask: SignInAsk): void {
  if (start(provider, ask) === 'code') {
    codeProvider.value = provider;
    mode.value = 'code';
  }
}

async function askPermissions(): Promise<void> {
  const known = providers.data.value ?? (await providers.refetch()).data ?? [];
  const provider = known.find((entry) => entry.key === person.value?.platform);

  if (!provider) {
    problem.value = 'noPermissions';

    return;
  }

  signIn(provider, { returnTo: welcomePath, role: 'broadcaster' });
}

// asked: the person just came back from the permission screen, so asking again would go round in a circle.
async function makeChannel(asked: boolean): Promise<void> {
  try {
    await createOwnChannel();
  } catch (error) {
    if (!(error instanceof Error))
      throw error;

    const refused = channelRefusalOf(error);

    if (refused) {
      problem.value = refused;

      return;
    }

    if (!needsStreamerPermissions(error))
      throw error;

    if (asked) {
      problem.value = 'noPermissions';

      return;
    }

    await askPermissions();

    return;
  }

  forgetChannelLists();
  await goTo(dashboardPath);
}

async function makeChannelAfterSignIn(): Promise<void> {
  await run('set-up', () =>
    makeChannel(true));

  stays.value = true;
}

async function watchOnly(): Promise<void> {
  await saveArrivalIntent('watch');
  await goTo(dashboardPath);
}

async function signOutHere(): Promise<void> {
  if (locked.value) return;

  busy.value = 'sign-out';

  try {
    await signOut();
    await goTo('/login');
  } finally {
    busy.value = null;
  }
}

function codeApproved(): void {
  takeStart();
  mode.value = 'choices';
  void makeChannelAfterSignIn();
}

function linkWith(provider: LoginProvider): void {
  signIn(provider, {
    returnTo: welcomePath,
    role: 'person',
    link: true,
  });
}

function useOtherPlatform(): void {
  const [only, ...others] = otherProviders.value;

  if (only && others.length === 0) {
    linkWith(only);

    return;
  }

  mode.value = 'platforms';
}

function decide(first: Arrival): void {
  if (refusal.value !== null) {
    stays.value = true;
  } else if (wantedChannel && !first.ownChannelId) {
    void makeChannelAfterSignIn();
  } else if (first.known) {
    void goTo(dashboardPath);
  } else {
    stays.value = true;
  }
}

// Only the first answer moves the person: later ones come while they read about helping.
watch(person, (first) => {
  if (first) {
    decide(first);
  }
}, { once: true });

// A bot from before this page has no such question; there the dashboard finds the way, as it always did.
watch(() => arrival.error.value, (error) => {
  if (error instanceof ApiError && error.status === 404) {
    void goTo(dashboardPath);
  }
});

const choices = useTemplateRef<HTMLElement>('choices');

// The page moves this focus, not the person, so no ring shows: on an opening page it reads as an error.
watch(choices, (shown) => {
  const setUp = shown?.querySelector<HTMLElement>('[data-action="set-up"]');

  if (setUp) {
    focusQuietly(setUp);
  }
}, { flush: 'post' });

const title = computed<string>(() =>
  person.value
    ? t('site.welcome.titleNamed', { name: person.value.displayName })
    : t('site.welcome.title'));
</script>

<template>
  <PublicTaskShell :brand="$t('site.login.brand')" align="upper">
    <PanelCard :title="title"
               heading="h1"
               tier="lead"
               pad
               class="w-full"
    >
      <InlineNotice
        v-if="arrival.isError.value && !person"
        tone="error"
        :error="arrival.error.value"
        @retry="arrival.refetch()"
      >
        {{ $t('site.welcome.unreachable') }}
      </InlineNotice>
      <PublicWait v-else-if="!person || !stays">
        {{ $t(busy === 'set-up' ? 'site.welcome.makingChannel' : 'site.welcome.loading') }}
      </PublicWait>
      <HelpModerate
        v-else-if="mode === 'moderate'"
        :login="person.login"
        :platform="platformName"
        :channels="person.channels ?? []"
        @back="mode = 'choices'"
      />
      <DeviceCodePanel
        v-else-if="mode === 'code' && codeProvider"
        :provider="codeProvider"
        role="broadcaster"
        @approved="codeApproved"
        @cancel="mode = 'choices'"
      />
      <TaskActions v-else-if="mode === 'platforms'">
        <p class="text-sm text-balance">{{ $t('site.welcome.platformsQuestion') }}</p>
        <PlatformButtons :providers="otherProviders" :leaving="leaving" @pick="linkWith" />
        <Button variant="ghost" :disabled="locked" @click="mode = 'choices'">{{ $t('site.welcome.back') }}</Button>
      </TaskActions>
      <div v-else ref="choices" class="flex flex-col gap-4">
        <InlineNotice v-if="problem" tone="error" :error="problem === 'failed' ? failure : null">
          {{ $t(`site.welcome.${problem}`, { platform: platformName }) }}
          <template v-if="problem === 'twoAccounts'" #action>
            <Button variant="outline"
                    size="sm"
                    data-action="sign-out"
                    :loading="busy === 'sign-out'"
                    @click="signOutHere"
            >
              {{ $t('frame.channel.deleted.signOut') }}
            </Button>
          </template>
          <template v-else-if="problem === 'channelDeleted'" #action>
            <Button variant="outline"
                    size="sm"
                    data-action="open-dashboard"
                    @click="goTo(dashboardPath)"
            >
              {{ $t('site.welcome.openDashboard') }}
            </Button>
          </template>
        </InlineNotice>
        <RefusalNotice v-else :providers="allProviders" />
        <TaskActions>
          <template v-if="choicesShown">
            <p class="text-sm text-balance text-muted-foreground">{{ $t('site.welcome.question') }}</p>
            <RowGroup>
              <SummaryRow
                pick
                main
                small-end
                data-action="set-up"
                :title="$t('site.welcome.setUp')"
                :detail="$t('site.welcome.setUpDetail')"
                :chevron="busy !== 'set-up'"
                :aria-busy="busy === 'set-up'"
                :disabled="locked"
                @click="run('set-up', () => makeChannel(false))"
              >
                <template #end><Spinner v-if="busy === 'set-up'" /></template>
              </SummaryRow>
              <SummaryRow
                pick
                small-end
                chevron
                data-action="moderate"
                :title="$t('site.welcome.moderate')"
                :detail="$t('site.welcome.moderateDetail')"
                :disabled="locked"
                @click="mode = 'moderate'"
              />
              <SummaryRow
                pick
                small-end
                data-action="watch"
                :title="$t('site.welcome.watch')"
                :detail="$t('site.welcome.watchDetail')"
                :chevron="busy !== 'watch'"
                :aria-busy="busy === 'watch'"
                :disabled="locked"
                @click="run('watch', watchOnly)"
              >
                <template #end><Spinner v-if="busy === 'watch'" /></template>
              </SummaryRow>
            </RowGroup>
          </template>
          <Button v-if="goOnShown"
                  :variant="choicesShown ? 'outline' : 'default'"
                  data-action="go-on"
                  :disabled="locked"
                  @click="goTo(goOnPath)"
          >
            {{ $t('site.welcome.goOn') }}
          </Button>
          <QuietLink v-if="choicesShown && otherProviders.length > 0"
                     class="mt-2"
                     data-action="other-platform"
                     :disabled="locked"
                     @click="useOtherPlatform"
          >
            {{
              otherProviders.length === 1
                ? $t('site.welcome.alreadyWith', { platform: otherProviders[0]?.displayName })
                : $t('site.welcome.alreadyOther')
            }}
          </QuietLink>
        </TaskActions>
      </div>
    </PanelCard>
  </PublicTaskShell>
</template>
