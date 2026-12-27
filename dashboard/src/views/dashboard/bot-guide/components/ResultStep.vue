<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The result: who speaks now, whether that bot is a moderator, and whether the streamer's own sign-in works. Each
// "no" stands beside its fix. Nothing is sent in chat unless the streamer clicks "Say hi in chat".
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import { useSayHello, type BotSetup } from '@/api/whiteLabelBot';
import ActionRow from '@/components/layout/ActionRow.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import ChatIdentityPreview from '@/views/dashboard/chat/components/ChatIdentityPreview.vue';
import WizardActions from '@/views/site/components/WizardActions.vue';

import { useGuideChannel } from '../useGuideChannel';

import BotModeratorRow from './BotModeratorRow.vue';
import SignInAgain from './SignInAgain.vue';

const words = 'dashboard.botGuide.result';

const props = defineProps<{ setup: BotSetup; signInBroken: boolean }>();

defineEmits<{
  again: [];
  connect: [];
  done: [];
}>();

const { t } = useI18n();
const { platform, channel, channelId } = useGuideChannel();
const onKick = computed(() => platform.value === 'kick');
const signInWords = computed(() =>
  onKick.value
    ? 'dashboard.botGuide.kick.signIn'
    : 'dashboard.botGuide.signIn');
const hello = useSayHello(channelId);
const failure = ref('');

const isStreamer = computed(() => props.setup.choice === 'streamer');
const isOwnBot = computed(() => props.setup.choice === 'own');
const bot = computed(() =>
  isStreamer.value
    ? null
    : props.setup.speakingBot ?? null);
// Our bot writes on Kick through the streamer's sign-in, so it has no account to report there.
const kickShared = computed(() =>
  onKick.value && props.setup.choice === 'shared' && props.setup.ownAccountCanChat
    ? { login: t('dashboard.botGuide.who.shared.fallback'), pictureUrl: null }
    : null);
const speaker = computed(() =>
  isStreamer.value
    ? props.setup.ownAccount ?? null
    : bot.value ?? kickShared.value);
const title = computed(() => {
  const name = speaker.value?.login;

  const platformWords = onKick.value
    ? 'dashboard.botGuide.kick.result'
    : words;

  return name === undefined
    ? t(`${platformWords}.silent`)
    : t(`${platformWords}.title`, { name });
});
// The shared bot stays a moderator where it was one before; taking that away is the streamer's own decision.
const formerBot = computed(() =>
  isOwnBot.value && bot.value
    ? props.setup.sharedBot?.login
    : undefined);

function sayHi(): void {
  failure.value = '';

  hello.mutate(undefined, {
    onError: (error: Error) => {
      failure.value = error instanceof ApiError
        ? t(error.messageKey)
        : t(`${words}.hello.failed`);
    },
  });
}
</script>

<template>
  <PanelCard pad tier="lead" :title="title">
    <div class="flex flex-col gap-4">
      <ChatIdentityPreview
        v-if="speaker"
        :name="speaker.login"
        :color="isStreamer ? channel?.chatColor : null"
        :picture="speaker.pictureUrl"
        :badges="[]"
        :text="isStreamer
          ? $t('dashboard.botGuide.who.streamer.line')
          : $t('dashboard.botGuide.who.botLine')"
      />
      <RowGroup>
        <ActionRow
          v-if="!speaker && (!onKick || isOwnBot)"
          data-slot="bot-away"
          :title="isOwnBot
            ? $t('dashboard.botGuide.result.ownAway.title')
            : $t('dashboard.botGuide.result.sharedAway.title')"
          :description="isOwnBot
            ? $t('dashboard.botGuide.result.ownAway.description')
            : $t('dashboard.botGuide.result.sharedAway.description')"
        >
          <Button v-if="isOwnBot" variant="outline" data-action="guide-reconnect" @click="$emit('connect')">
            {{ $t('dashboard.botGuide.result.ownAway.action') }}
          </Button>
        </ActionRow>
        <BotModeratorRow v-if="bot && !onKick" :bot="bot" :is-moderator="setup.isModerator" />
        <ActionRow
          v-if="signInBroken"
          data-slot="streamer-sign-in"
          :title="$t(`${signInWords}.title`)"
          :description="$t(`${signInWords}.description`)"
        >
          <SignInAgain />
        </ActionRow>
        <ActionRow v-else data-slot="streamer-sign-in">
          <template #text>
            <StatusBadge tone="ok" class="whitespace-normal" :label="$t(`${signInWords}.works`)" />
          </template>
        </ActionRow>
        <ActionRow
          v-if="isOwnBot && bot"
          data-slot="say-hi"
          :title="$t('dashboard.botGuide.result.hello.title')"
          :description="hello.isSuccess.value
            ? $t('dashboard.botGuide.result.hello.sent')
            : $t('dashboard.botGuide.result.hello.description')"
        >
          <Button
            variant="outline"
            data-action="guide-say-hi"
            :disabled="hello.isPending.value"
            @click="sayHi"
          >
            <Spinner v-if="hello.isPending.value" aria-hidden="true" />
            {{ $t('dashboard.botGuide.result.hello.action') }}
          </Button>
        </ActionRow>
      </RowGroup>
      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
      <p v-if="formerBot" data-slot="unmod-hint" class="text-sm text-balance text-muted-foreground">
        {{ $t('dashboard.botGuide.result.unmod', { name: formerBot }) }}
      </p>
      <p class="text-sm text-balance text-muted-foreground">
        {{ $t('dashboard.botGuide.result.change') }}
      </p>
    </div>
    <template #footer>
      <WizardActions>
        <template #back>
          <Button variant="outline" data-action="guide-again" @click="$emit('again')">
            {{ $t('dashboard.botGuide.result.again') }}
          </Button>
        </template>
        <template #next>
          <Button data-action="guide-done" @click="$emit('done')">
            {{ $t('dashboard.botGuide.result.done') }}
          </Button>
        </template>
      </WizardActions>
    </template>
  </PanelCard>
</template>
