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
import Coin from '~icons/nnz/coin';

import type { ChatLine } from '@/api/chat';

import { emoteVars, type ChatDisplay } from '../chatDisplay';
import ChatFragments from './ChatFragments.vue';
import ChatLineFrame from './ChatLineFrame.vue';
import RedemptionWords from './RedemptionWords.vue';

const props = defineProps<{
  line: ChatLine;
  display: ChatDisplay;
  me?: string | null;
  compact?: boolean;
}>();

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
      <span class="block text-pretty">
        <RedemptionWords
          v-if="line.redemption"
          :line="line"
          :redemption="line.redemption"
          :display="display"
        />
      </span>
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
