<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who speaks in this channel: its own bot, the shared bot, the streamer's own account, or nobody yet. The page
// connects an own bot with a device code (the browser sign-in is the fallback inside that flow), and it is the
// place where the streamer takes a bot out of chat again.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import ChatBot from '~icons/nnz/chat-bot';

import { ApiError } from '@/api/errors';
import { useBotStatus } from '@/api/home';
import { useBotSetup, useChooseBot, useDisconnectBot } from '@/api/whiteLabelBot';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ConnectionRow, { type ConnectionState } from '@/components/layout/ConnectionRow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Avatar, AvatarFallback, AvatarImage } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useKickChannel } from '@/composables/useKickChannel';

import ActionRow from '@/components/layout/ActionRow.vue';
import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import BotLoginPanel from './components/BotLoginPanel.vue';
import KickVoicePanel from './components/KickVoicePanel.vue';

const words = 'dashboard.settings.whiteLabelBot';

const { t } = useI18n();
const { channelId, current } = useCurrentChannel();
const kickChannel = useKickChannel();
// A Kick channel has no Twitch chat, so only the Kick answer shows while it is open.
const onKick = computed(() => current.value?.provider === 'kick');
const { can } = useCan();
const status = useBotStatus(channelId);
const setup = useBotSetup(channelId);
const disconnect = useDisconnectBot(channelId);
const choose = useChooseBot(channelId);

const loggingIn = ref(false);
const confirming = ref(false);
const takingOut = ref(false);

// own and signedOut: the channel has its own bot, working or not. sharedAway: the shared bot was picked, and it is
// not connected now.
type Speaker = 'own' | 'signedOut' | 'shared' | 'sharedAway' | 'self' | 'none';

const bot = computed(() => status.data.value ?? null);
const speaker = computed<Speaker>(() => {
  if (bot.value?.connected === true) {
    return bot.value.usesSharedBot === true
      ? 'shared'
      : 'own';
  }

  if (bot.value?.usesSharedBot === false)
    return 'signedOut';

  if (setup.data.value?.choice === 'streamer')
    return 'self';

  return setup.data.value?.choice === 'shared'
    ? 'sharedAway'
    : 'none';
});
const rowStates = {
  own: 'connected',
  signedOut: 'attention',
  shared: 'connected',
  sharedAway: 'attention',
  self: 'connected',
  none: 'disconnected',
} as const satisfies Record<Speaker, ConnectionState>;
const connected = computed(() => speaker.value === 'own');
const hasOwnBot = computed(() => connected.value || speaker.value === 'signedOut');
const hasSharedBot = computed(() => speaker.value === 'shared' || speaker.value === 'sharedAway');
const canLogIn = computed(() => can('channelbot:connect'));
const ownBotAllowed = computed(() => setup.data.value?.ownBotAllowed !== false);
const name = computed(() =>
  bot.value?.displayName ?? bot.value?.login ?? t(`${words}.disconnect.ownBot`));
const sharedName = computed(() => bot.value?.login ?? setup.data.value?.sharedBot?.login ?? '');

const rowName = computed(() => {
  if (connected.value)
    return name.value;

  return speaker.value === 'shared'
    ? t(`${words}.shared.titleNamed`, { login: sharedName.value })
    : t(`${words}.${speaker.value}.title`);
});
const rowDetail = computed(() => {
  if (!connected.value)
    return t(`${words}.${speaker.value}.description`);

  return bot.value?.login
    ? t(`${words}.handle`, { login: bot.value.login })
    : undefined;
});

// The one sign-in row: another account for a working bot, the same one again for a signed-out bot, or the first.
const signIn = computed(() => {
  const keys = {
    own: {
      title: 'replace.title',
      description: 'replace.description',
      action: 'replace.action',
    },
    signedOut: {
      title: 'signedOut.actionTitle',
      description: 'signedOut.actionDescription',
      action: 'signedOut.action',
    },
    first: {
      title: 'connect.title',
      description: 'connect.description',
      action: 'connect.action',
    },
  } as const satisfies Record<string, Record<string, string>>;
  const chosen = speaker.value === 'own' || speaker.value === 'signedOut'
    ? keys[speaker.value]
    : keys.first;

  return {
    title: t(`${words}.${chosen.title}`),
    description: t(`${words}.${chosen.description}`),
    action: t(`${words}.${chosen.action}`),
  };
});

const state = computed<PanelState>(() => {
  if (status.isError.value)
    return 'error';

  return status.isPending.value
    ? 'loading'
    : 'ready';
});

function failureText(error: Error, fallbackKey: string): string {
  return error instanceof ApiError
    ? t(error.messageKey)
    : t(fallbackKey);
}

function onConnected(): void {
  loggingIn.value = false;
  toast.success(t('dashboard.settings.whiteLabelBot.connectedToast'));
}

function confirmDisconnect(): void {
  disconnect.mutate(undefined, {
    onSuccess: () => {
      confirming.value = false;
      toast.success(t('dashboard.settings.whiteLabelBot.disconnectedToast'));
    },
    onError: (error: Error) =>
      toast.error(failureText(error, 'dashboard.settings.whiteLabelBot.disconnectFailed')),
  });
}

function takeOut(): void {
  choose.mutate(null, {
    onSuccess: () => {
      takingOut.value = false;
      toast.success(t(`${words}.takeOut.done`));
    },
    onError: (error: Error) => toast.error(failureText(error, `${words}.takeOut.failed`)),
  });
}
</script>

<template>
  <SettingsPageFrame>
    <template v-if="canLogIn" #actions>
      <Button as-child variant="outline">
        <RouterLink :to="{ name: 'dashboard-bot-guide' }">
          {{ $t('dashboard.settings.whiteLabelBot.openGuide') }}
        </RouterLink>
      </Button>
    </template>
    <PanelCard
      v-if="!onKick"
      data-view="white-label-bot"
      pad
      :title="$t('dashboard.settings.whiteLabelBot.title')"
      :description="$t('dashboard.settings.whiteLabelBot.description')"
      :state="state"
      :error-text="$t('dashboard.settings.whiteLabelBot.loadFailed')"
      :error="status.error.value"
      @retry="status.refetch()"
    >
      <RowGroup>
        <ConnectionRow
          :name="rowName"
          :state="rowStates[speaker]"
          :detail="rowDetail"
        >
          <template #leading>
            <Avatar class="size-10">
              <AvatarImage v-if="bot?.profileImageUrl" :src="bot.profileImageUrl" :alt="name" />
              <AvatarFallback>
                <ChatBot class="size-5 text-muted-foreground" data-slot="bot-fallback-icon" aria-hidden="true" />
              </AvatarFallback>
            </Avatar>
          </template>
        </ConnectionRow>
        <BotLoginPanel
          v-if="loggingIn && canLogIn"
          @cancel="loggingIn = false"
          @connected="onConnected"
        />
        <ActionRow
          v-else-if="canLogIn && !ownBotAllowed"
          :title="$t('dashboard.settings.whiteLabelBot.connect.title')"
          :description="$t('dashboard.settings.whiteLabelBot.connect.notInPlan')"
        >
          <Button as-child variant="outline">
            <RouterLink :to="{ name: 'dashboard-settings-billing' }">
              {{ $t('dashboard.settings.whiteLabelBot.connect.seePlans') }}
            </RouterLink>
          </Button>
        </ActionRow>
        <ActionRow
          v-else-if="canLogIn"
          :title="signIn.title"
          :description="signIn.description"
        >
          <Button :variant="connected ? 'outline' : 'default'" @click="loggingIn = true">
            {{ signIn.action }}
          </Button>
        </ActionRow>
        <ActionRow
          v-if="hasSharedBot && !loggingIn && canLogIn"
          :title="$t('dashboard.settings.whiteLabelBot.takeOut.title')"
          :description="$t('dashboard.settings.whiteLabelBot.takeOut.description')"
        >
          <Button variant="outline" @click="takingOut = true">
            {{ $t('dashboard.settings.whiteLabelBot.takeOut.action') }}
          </Button>
        </ActionRow>
        <ActionRow
          v-if="hasOwnBot && !loggingIn && can('channelbot:disconnect')"
          :title="$t('dashboard.settings.whiteLabelBot.disconnect.title')"
          :description="$t('dashboard.settings.whiteLabelBot.disconnect.description')"
        >
          <Button variant="outline" @click="confirming = true">
            {{ $t('dashboard.settings.whiteLabelBot.disconnect.action') }}
          </Button>
        </ActionRow>
      </RowGroup>
    </PanelCard>
    <KickVoicePanel v-if="kickChannel?.channelId" :channel-id="kickChannel.channelId" />
    <ConfirmDialog
      v-model:open="confirming"
      :title="$t('dashboard.settings.whiteLabelBot.disconnect.confirmTitle', { name })"
      :description="$t('dashboard.settings.whiteLabelBot.disconnect.description')"
      :consequences="[
        $t('dashboard.settings.whiteLabelBot.disconnect.consequenceSilent'),
        $t('dashboard.settings.whiteLabelBot.disconnect.consequenceAccount'),
      ]"
      :action="$t('dashboard.settings.whiteLabelBot.disconnect.action')"
      :pending="disconnect.isPending.value"
      @confirm="confirmDisconnect"
    />
    <ConfirmDialog
      v-model:open="takingOut"
      :title="$t('dashboard.settings.whiteLabelBot.takeOut.confirmTitle', { name: sharedName })"
      :description="$t('dashboard.settings.whiteLabelBot.takeOut.consequenceBack')"
      :consequences="[
        $t('dashboard.settings.whiteLabelBot.takeOut.consequenceSilent'),
        $t('dashboard.settings.whiteLabelBot.takeOut.consequenceModerator', { name: sharedName }),
      ]"
      :action="$t('dashboard.settings.whiteLabelBot.takeOut.action')"
      :pending="choose.isPending.value"
      @confirm="takeOut"
    />
  </SettingsPageFrame>
</template>
