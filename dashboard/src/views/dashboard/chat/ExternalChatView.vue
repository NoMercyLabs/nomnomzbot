<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Viewer chat for a Twitch channel this deployment does not serve (chat-client.md 9a "Any Twitch channel").
// The channel is named by its login in the address and found by its Twitch id in `?id=`. It reads the live
// lines the hub pushes on the viewer's own token and sends on that token. There is no history and no
// moderation here. Send is the one primary action; a missing Twitch permission shows the grant prompt.
import { computed, nextTick, ref, useTemplateRef } from 'vue';
import { useRoute } from 'vue-router';

import { useCurrentUser } from '@/api/auth';
import { chatMessageMaxLength, type ChatLine as ChatLineData } from '@/api/chat';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import OwnPermissionNotice from '@/components/layout/OwnPermissionNotice.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import VirtualList from '@/components/layout/VirtualList.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { askForPermission } from '@/composables/ownPermission';
import { useBackLayer } from '@/composables/useBackCloses';
import type { PanelState } from '@/composables/usePanelState';
import { useExternalChat, type ExternalChatLink } from '@/realtime/useExternalChat';

import { useChatDisplay } from './chatDisplay';
import { spokenLine } from './chatEvents';
import ChatLine from './components/ChatLine.vue';
import ReplyBanner from './components/ReplyBanner.vue';
import { useLineActions } from './lineActions';
import { useChatBodyStyle } from './useChatBodyStyle';
import { useKeptText } from './useKeptText';

const route = useRoute();
const login = computed(() =>
  String(route.params.channel ?? ''));
const twitchId = String(route.query.id ?? '');

const chat = useExternalChat(twitchId);

const LINK_STATE = {
  joining: 'loading',
  joined: 'empty',
  refused: 'empty',
  failed: 'error',
} as const satisfies Record<ExternalChatLink, PanelState>;

const state = computed<PanelState>(() =>
  chat.lines.value.length > 0
    ? 'ready'
    : LINK_STATE[chat.link.value]);

// A chat that did not open says so in the panel, and a missing permission has its own prompt.
const sendFailed = computed<boolean>(() =>
  chat.link.value === 'joined' && chat.failure.value !== null && chat.missingScope.value === null);

const body = useTemplateRef<HTMLElement>('body');
const bodyStyle = useChatBodyStyle(body, { viewer: true, poppedOut: () => false });
const display = useChatDisplay();
const feedRoom = useTemplateRef<HTMLElement>('feedRoom');
const lineActions = useLineActions(feedRoom);
const lineMenuOpen = ref(false);
const currentUser = useCurrentUser();
const me = computed<string | null>(() => currentUser.data.value?.username ?? null);

const keptText = useKeptText(() => twitchId, () => text.value);
const text = ref(keptText.take());
const sending = ref(false);
const canSend = computed(() =>
  text.value.trim() !== '' && !sending.value);

async function submit(): Promise<void> {
  if (!canSend.value) return;

  sending.value = true;

  const sent = await chat.send(text.value.trim(), replyTo.value?.id ?? null);

  sending.value = false;

  if (sent) {
    text.value = '';
    replyTo.value = null;
  } else if (chat.missingScope.value) {
    askForPermission(chat.missingScope.value);
  }
}

const replyTo = ref<ChatLineData | null>(null);
const box = useTemplateRef<HTMLFormElement>('box');

async function startReply(line: ChatLineData): Promise<void> {
  replyTo.value = line;
  await nextTick();
  box.value?.querySelector('input')?.focus();
}

// On a phone the back button ends the reply first, like the composer of the main chat.
useBackLayer(computed(() => replyTo.value !== null), () => {
  replyTo.value = null;
});

</script>

<template>
  <PageHeader :title="login" :crumb="$t('dashboard.chat.external.crumb')" />
  <div
    ref="body"
    data-page-body
    :style="bodyStyle"
    class="flex min-h-0 flex-1 flex-col gap-3 p-6 max-md:py-0"
  >
    <InlineNotice v-if="sendFailed" tone="error" compact class="max-md:px-4 max-md:pt-3">
      {{ $t('dashboard.chat.external.sendFailed') }} {{ chat.failure.value }}
    </InlineNotice>
    <PanelCard
      class="min-h-96 flex-1"
      tier="lead"
      :title="login"
      :description="$t('dashboard.chat.external.note')"
      :state="state"
      :empty-text="chat.link.value === 'refused' ? $t('dashboard.chat.external.refused') : $t('dashboard.chat.external.empty')"
      :error-text="[$t('dashboard.chat.external.failed'), chat.failure.value].filter(Boolean).join(' ')"
      @retry="chat.join()"
    >
      <div ref="feedRoom" class="flex h-full min-h-80 flex-col phone:min-h-0">
        <VirtualList
          stick
          :hold="lineMenuOpen"
          :items="chat.lines.value"
          :spoken="spokenLine"
          :item-key="(line: ChatLineData) => line.id"
          :estimate-size="40"
          :label="$t('dashboard.chat.feed.label')"
        >
          <template #default="{ item, index }">
            <ChatLine
              :line="item"
              :channel-id="null"
              :display="display"
              :index="index"
              :me="me"
              :channel-login="login"
              :actions="lineActions"
              viewer
              external
              @menu="lineMenuOpen = $event"
              @reply="startReply"
            />
          </template>
        </VirtualList>
      </div>
      <template #footer>
        <OwnPermissionNotice
          v-if="chat.missingScope.value"
          class="mb-2"
          :permission="chat.missingScope.value"
        />
        <ReplyBanner v-if="replyTo" class="mb-2" :line="replyTo" @cancel="replyTo = null" />
        <form ref="box" class="flex items-center gap-2" @submit.prevent="submit">
          <Input
            v-model="text"
            data-external-chat-input
            :maxlength="chatMessageMaxLength"
            :placeholder="$t('dashboard.chat.external.placeholder', { name: login })"
            :aria-label="$t('dashboard.chat.external.placeholder', { name: login })"
          />
          <Button type="submit" :loading="sending" :disabled="!canSend">
            {{ $t('dashboard.chat.external.send') }}
          </Button>
        </form>
      </template>
    </PanelCard>
  </div>
</template>
