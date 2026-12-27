<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Step two of an own bot: what is needed, and the sign-in as that bot. The usual mistake is a browser that is still
// signed in to Twitch as the streamer, so the account to use is named before the code shows. Kick signs in through
// its own window and gives whichever account is signed in on kick.com, so that mistake is named afterwards.
import { useQueryClient } from '@tanstack/vue-query';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { botStatusKey } from '@/api/home';
import type { BotSetup } from '@/api/whiteLabelBot';
import ConnectionRow from '@/components/layout/ConnectionRow.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import { Spinner } from '@/components/ui/spinner';
import { useKickConnect } from '@/composables/useKickConnect';
import BotLoginPanel from '@/views/dashboard/settings/white-label-bot/components/BotLoginPanel.vue';
import WizardActions from '@/views/site/components/WizardActions.vue';
import ChatBot from '~icons/nnz/chat-bot';

import { useGuideChannel } from '../useGuideChannel';

const props = defineProps<{ setup: BotSetup }>();
const emit = defineEmits<{ back: []; next: [] }>();

const { t } = useI18n();
const queries = useQueryClient();
const { platform, channel, channelId } = useGuideChannel();
const kick = useKickConnect();
const signingIn = ref(false);

const onKick = computed(() => platform.value === 'kick');
const signupUrl = computed(() =>
  onKick.value
    ? 'https://kick.com'
    : 'https://www.twitch.tv/signup');
const words = computed(() =>
  onKick.value
    ? 'dashboard.botGuide.kick.connect'
    : 'dashboard.botGuide.connect');
const speaking = computed(() =>
  props.setup.choice === 'own'
    ? props.setup.speakingBot ?? null
    : null);
const isStreamerItself = computed(() =>
  speaking.value !== null &&
  speaking.value.twitchUserId === props.setup.ownAccount?.twitchUserId);
const bot = computed(() =>
  isStreamerItself.value
    ? null
    : speaking.value);
const streamer = computed(() => props.setup.ownAccount?.login ?? channel.value?.displayName ?? '');

// The Kick window closes without a word, so a new bot account is how this step knows the sign-in worked.
watch(() => bot.value?.twitchUserId, (account) => {
  if (onKick.value && account !== undefined) {
    emit('next');
  }
});

function signIn(): void {
  if (onKick.value) {
    void kick.start('kick_bot');
  } else {
    signingIn.value = true;
  }
}

function onConnected(): void {
  signingIn.value = false;
  void queries.invalidateQueries({ queryKey: botStatusKey(channelId.value) });
  emit('next');
}
</script>

<template>
  <PanelCard pad tier="lead" :title="$t('dashboard.botGuide.connect.title')">
    <RowGroup v-if="signingIn">
      <BotLoginPanel @cancel="signingIn = false" @connected="onConnected" />
    </RowGroup>
    <RowGroup v-else-if="bot">
      <ConnectionRow
        :name="bot.login"
        state="connected"
        :detail="$t('dashboard.botGuide.connect.connected')"
      >
        <template #leading>
          <Avatar class="size-10">
            <AvatarImage v-if="bot.pictureUrl" :src="bot.pictureUrl" alt="" />
            <AvatarFallback>
              <ChatBot class="size-5 text-muted-foreground" aria-hidden="true" />
            </AvatarFallback>
          </Avatar>
        </template>
        <template #actions>
          <Button
            variant="outline"
            data-action="guide-other-account"
            :disabled="kick.pending.value"
            @click="signIn"
          >
            {{ $t('dashboard.botGuide.connect.other') }}
          </Button>
        </template>
      </ConnectionRow>
    </RowGroup>
    <ol v-else class="m-0 flex list-decimal flex-col gap-4 pl-5 text-sm">
      <li class="pl-1">
        <p class="font-medium text-balance">{{ t(`${words}.account.title`) }}</p>
        <p class="text-balance text-muted-foreground">{{ t(`${words}.account.description`) }}</p>
        <Button as-child variant="outline" class="mt-2">
          <a
            :href="signupUrl"
            target="_blank"
            rel="noopener noreferrer"
            data-action="guide-signup"
          >{{ t(`${words}.account.action`) }}</a>
        </Button>
      </li>
      <li class="pl-1">
        <p class="font-medium text-balance">{{ t(`${words}.asBot.title`, { name: streamer }) }}</p>
        <p class="text-balance text-muted-foreground">{{ t(`${words}.asBot.description`) }}</p>
      </li>
    </ol>
    <InlineNotice
      v-if="onKick && isStreamerItself"
      tone="warning"
      role="status"
      class="mt-4"
      data-slot="kick-own-account"
      :title="$t('dashboard.botGuide.kick.connect.ownAccount.title')"
    >
      <p class="text-balance">{{ $t('dashboard.botGuide.kick.connect.ownAccount.description') }}</p>
    </InlineNotice>
    <template v-if="!signingIn" #footer>
      <WizardActions>
        <template #back>
          <Button variant="outline" data-action="guide-back" @click="$emit('back')">
            {{ $t('dashboard.botGuide.back') }}
          </Button>
        </template>
        <template #next>
          <Button v-if="bot" data-action="guide-next" @click="$emit('next')">
            {{ $t('dashboard.botGuide.next') }}
          </Button>
          <Button
            v-else
            data-action="guide-sign-in-bot"
            :disabled="kick.pending.value"
            @click="signIn"
          >
            <Spinner v-if="kick.pending.value" aria-hidden="true" />
            {{ $t('dashboard.botGuide.connect.action') }}
          </Button>
        </template>
      </WizardActions>
    </template>
  </PanelCard>
</template>
