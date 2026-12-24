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

type Step = 'who' | 'name' | 'connect' | 'moderator' | 'finish';

// The steps before the result, for each account that can speak.
const paths = {
  own: ['who', 'connect', 'moderator'],
  shared: ['who'],
  streamer: ['who', 'name'],
} as const satisfies Record<BotVoice, readonly Step[]>;

// The result page follows a role given or a bot signed out elsewhere without a reload.
const refreshMs = 5000;

const { t } = useI18n();
const router = useRouter();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const setup = useBotSetup(channelId, refreshMs);
const connections = useConnections(channelId);
const choose = useChooseBot(channelId);
const { needsChoice, postpone } = useBotChoice();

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

const path = computed<readonly Step[]>(() => paths[picked.value ?? 'shared']);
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

const signInBroken = computed(() =>
  connections.data.value?.some((row) => row.provider === 'twitch' && row.needsReauth) ?? false);

function goTo(next: Step): void {
  failure.value = '';
  opened.value = next;
}

function store(choice: BotPick): void {
  failure.value = '';

  choose.mutate(choice, {
    onSuccess: () => goTo('finish'),
    onError: (error: Error) => {
      failure.value = error instanceof ApiError
        ? t(error.messageKey)
        : t('dashboard.botGuide.saveFailed');
    },
  });
}

function afterWho(): void {
  if (picked.value === 'own') {
    goTo('connect');
  } else if (picked.value === 'streamer') {
    goTo('name');
  } else {
    store('shared');
  }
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
            @confirm="store('streamer')"
          />
          <ConnectStep
            v-else-if="step === 'connect'"
            :setup="setup.data.value"
            @back="goTo('who')"
            @next="goTo('moderator')"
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
    </div>
  </PageBody>
</template>
