<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The guide that asks a streamer who speaks in chat. It opens by itself while nothing is chosen (useBotGuideOpener),
// from the card on home, and from the Bot account page. A stored choice opens it at the result.
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { onBeforeRouteLeave, useRouter } from 'vue-router';

import { ApiError } from '@/api/errors';
import { useConnections } from '@/api/home';
import { useBotSetup, useChooseBot, type BotPick } from '@/api/whiteLabelBot';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { useBotChoice } from '@/composables/useBotChoice';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { oneOf } from '@/lib/array';
import StepsFrame from '@/views/site/setup/components/StepsFrame.vue';

import ConnectStep from './components/ConnectStep.vue';
import ModeratorStep from './components/ModeratorStep.vue';
import OwnAccountStep from './components/OwnAccountStep.vue';
import ResultStep from './components/ResultStep.vue';
import SignInFirst from './components/SignInFirst.vue';
import WhoStep from './components/WhoStep.vue';
import { botVoices, type BotVoice } from './botVoice';
import { useGuideChannel } from './useGuideChannel';

type Step = 'who' | 'name' | 'connect' | 'moderator' | 'finish';

// The steps before the result, for each account that can speak.
const paths = {
  own: ['who', 'connect', 'moderator'],
  shared: ['who'],
  streamer: ['who', 'name'],
} as const satisfies Record<BotVoice, readonly Step[]>;

// Kick has no moderator role to give, so an own bot is ready once it is signed in.
const kickPaths = {
  ...paths,
  own: ['who', 'connect'],
} as const satisfies Record<BotVoice, readonly Step[]>;

// The result page follows a role given or a bot signed out elsewhere without a reload.
const refreshMs = 5000;

const { t } = useI18n();
const router = useRouter();
const { channelId: openId } = useCurrentChannel();
const { platform, channel, channelId } = useGuideChannel();
const { can } = useCan();
const setup = useBotSetup(channelId, refreshMs);
// The sign-ins belong to the channel that is open, also while the guide asks for its Kick channel.
const connections = useConnections(openId);
const choose = useChooseBot(channelId);
const { needsChoice, postpone } = useBotChoice(channel);

const pick = ref<BotVoice>();
const opened = ref<Step>();
const failure = ref('');
const body = useTemplateRef<HTMLElement>('body');

const state = usePanelState(setup);
const stored = computed(() => oneOf(botVoices, setup.data.value?.choice ?? undefined));
const picked = computed<BotVoice | undefined>(() => pick.value ?? stored.value);
const step = computed<Step>(() => {
  if (opened.value !== undefined)
    return opened.value;

  return stored.value === undefined
    ? 'who'
    : 'finish';
});

const path = computed<readonly Step[]>(() => {
  const voice = picked.value ?? 'shared';

  return platform.value === 'kick'
    ? kickPaths[voice]
    : paths[voice];
});
const position = computed(() =>
  step.value === 'finish'
    ? path.value.length
    : path.value.indexOf(step.value));
const steps = computed(() =>
  path.value.map((key, index) => ({
    key: `bot_${key}`,
    title: t(`dashboard.botGuide.steps.${key}`),
    complete: index < position.value,
  })));

const signInBroken = computed(() => {
  const expired = connections.data.value?.some(
    (row) => row.provider === platform.value && row.needsReauth,
  ) ?? false;

  // A Kick sign-in that may not write is as dead as an expired one: nothing can speak until it is renewed.
  return platform.value === 'kick'
    ? expired || setup.data.value?.ownAccountCanChat === false
    : expired;
});

// The own Kick bot that another choice would sign out, and the choice that waits for the yes.
const signingOut = computed(() =>
  platform.value === 'kick'
    ? setup.data.value?.speakingBot?.login
    : undefined);
const waiting = ref<'shared' | 'streamer'>();
const consequences = computed(() => {
  const name = signingOut.value;

  if (name === undefined || waiting.value === undefined)
    return [];

  return [
    t('dashboard.botGuide.kick.signOut.signedOut', { name }),
    t(`dashboard.botGuide.kick.signOut.${waiting.value}`),
    t('dashboard.botGuide.kick.signOut.again'),
  ];
});

function goTo(next: Step): void {
  failure.value = '';
  opened.value = next;
}

function store(choice: BotPick): void {
  failure.value = '';

  choose.mutate(choice, {
    onSuccess: () => {
      waiting.value = undefined;
      goTo('finish');
    },
    onError: (error: Error) => {
      failure.value = error instanceof ApiError
        ? t(error.messageKey)
        : t('dashboard.botGuide.saveFailed');
    },
  });
}

// Another voice signs the own Kick bot out, so that is asked first.
function decide(choice: 'shared' | 'streamer'): void {
  if (signingOut.value === undefined) {
    store(choice);
  } else {
    waiting.value = choice;
  }
}

function confirmSignOut(): void {
  if (waiting.value !== undefined) {
    store(waiting.value);
  }
}

function closeSignOut(open: boolean): void {
  if (!open) {
    waiting.value = undefined;
  }
}

function afterWho(): void {
  if (picked.value === 'own') {
    goTo('connect');
  } else if (picked.value === 'streamer') {
    goTo('name');
  } else {
    decide('shared');
  }
}

function afterConnect(): void {
  goTo(platform.value === 'kick'
    ? 'finish'
    : 'moderator');
}

function leave(): void {
  void router.push({ name: 'dashboard-home' });
}

// Any way out of the guide counts as "Later" for this visit, so home does not send the person straight back.
onBeforeRouteLeave(() => {
  if (needsChoice.value) {
    postpone();
  }
});

// The next step starts at its own top, also for a keyboard or a screen reader.
watch(step, async () => {
  await nextTick();
  body.value?.focus();
});
</script>

<template>
  <PageHeader :title="$t('dashboard.botGuide.title')">
    <template v-if="needsChoice" #actions>
      <Button variant="ghost" data-action="guide-later" @click="leave">
        {{ $t('dashboard.botGuide.later') }}
      </Button>
    </template>
  </PageHeader>
  <PageBody data-view="bot-guide">
    <div class="mx-auto flex w-full max-w-2xl flex-col gap-6">
      <PanelCard
        v-if="state !== 'ready' || !setup.data.value"
        :title="$t('dashboard.botGuide.who.title')"
        :state="state"
        :error-text="$t('dashboard.botGuide.loadFailed')"
        @retry="setup.refetch()"
      />
      <SignInFirst
        v-else-if="can('channelbot:connect') && signInBroken && step !== 'finish'"
      />
      <template v-else-if="can('channelbot:connect')">
        <StepsFrame
          :steps="steps"
          :current="position"
          :finish-title="$t('dashboard.botGuide.steps.finish')"
        />
        <div
          ref="body"
          tabindex="-1"
          :data-step="step"
          class="flex flex-col gap-3 outline-none"
        >
          <WhoStep
            v-if="step === 'who'"
            v-model:pick="pick"
            :setup="setup.data.value"
            :stored="stored"
            :pending="choose.isPending.value"
            @next="afterWho"
          />
          <OwnAccountStep
            v-else-if="step === 'name'"
            :setup="setup.data.value"
            :pending="choose.isPending.value"
            @back="goTo('who')"
            @confirm="decide('streamer')"
          />
          <ConnectStep
            v-else-if="step === 'connect'"
            :setup="setup.data.value"
            @back="goTo('who')"
            @next="afterConnect"
          />
          <ModeratorStep
            v-else-if="step === 'moderator'"
            :setup="setup.data.value"
            @back="goTo('connect')"
            @next="goTo('finish')"
          />
          <ResultStep
            v-else
            :setup="setup.data.value"
            :sign-in-broken="signInBroken"
            @again="goTo('who')"
            @connect="goTo('connect')"
            @done="leave"
          />
          <InlineNotice v-if="failure" tone="error">{{ failure }}</InlineNotice>
        </div>
      </template>
      <ConfirmDialog
        :open="waiting !== undefined"
        :title="$t('dashboard.botGuide.kick.signOut.title', { name: signingOut })"
        :consequences="consequences"
        :action="$t('dashboard.botGuide.kick.signOut.action')"
        :pending="choose.isPending.value"
        @update:open="closeSignOut"
        @confirm="confirmSignOut"
      />
    </div>
  </PageBody>
</template>
