<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A redemption in the chat feed: who redeemed what, what it cost, and the words the viewer added.
// It is a line like any other with a "Reward redeemed" header and a quiet highlight.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import Coin from '~icons/nnz/coin';

import type { ChatLine } from '@/api/chat';
import UserName from '@/components/layout/UserName.vue';

import { emoteVars, type ChatDisplay } from '../chatDisplay';
import ChatFragments from './ChatFragments.vue';
import ChatLineFrame from './ChatLineFrame.vue';

const props = defineProps<{
  line: ChatLine;
  display: ChatDisplay;
  me?: string | null;
  compact?: boolean;
}>();

const { t, te, locale } = useI18n();

// Twitch's fixed reward and Power-up types have a name here; a streamer's own title shows as written.
const fixedKinds = new Set(['automatic_reward', 'power_up']);

const title = computed<string>(() => {
  const key = `dashboard.chat.redemption.types.${props.line.redemption?.title}`;
  const fixed = fixedKinds.has(props.line.redemption?.kind ?? '');

  return fixed && te(key)
    ? t(key)
    : (props.line.redemption?.title ?? '');
});

const cost = computed<string>(() => {
  const unit = props.line.redemption?.costUnit ?? 'channel_points';
  const amount = (props.line.redemption?.cost ?? 0).toLocaleString(locale.value);

  return t(`dashboard.chat.redemption.cost.${unit}`, { amount });
});

const inputStyle = computed(() =>
  emoteVars(props.line, props.display));
</script>

<template>
  <ChatLineFrame
    :data-line-id="line.id"
    data-redemption
    :data-kind="line.redemption?.kind"
    :display="display"
    :timestamp="line.timestamp"
    :compact="compact"
  >
    <template #icon>
      <Coin class="size-4" />
    </template>
    <template #label>
      {{ $t('dashboard.chat.redemption.label') }}
    </template>
    <p class="wrap-anywhere">
      <UserName :user-id="line.userId" :name="line.displayName" />
      <span class="ms-1 text-muted-foreground">{{ $t('dashboard.chat.redemption.redeemed') }}</span>
      <strong data-redemption-title class="ms-1 font-medium">{{ title }}</strong>
      <span data-redemption-cost class="ms-1 tabular-nums text-muted-foreground">{{ cost }}</span>
      <span
        v-if="line.message"
        data-redemption-input
        class="block"
        :style="inputStyle"
      >
        <ChatFragments
          v-if="line.fragments.length"
          :fragments="line.fragments"
          :display="display"
          :me="me ?? null"
        />
        <template v-else>{{ line.message }}</template>
      </span>
    </p>
  </ChatLineFrame>
</template>
