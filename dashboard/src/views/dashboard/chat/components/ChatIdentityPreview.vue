<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The owner's own line as chat draws it: badge marks and name in one head, then the message in the same
// text flow, so a long message wraps under the head like in the feed. It draws with the feed's own pieces.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChatLine } from '@/api/chat';

import { chatDisplayDefaults, emoteVars, shownNameColor } from '../chatDisplay';
import type { BadgeMark } from '../chatIdentityBadges';
import ChatFragments from './ChatFragments.vue';

const props = defineProps<{
  name: string;
  color: string | null | undefined;
  badges: BadgeMark[];
  // The words of the line, and the picture of the account beside its name. The chat identity panel uses neither.
  text?: string;
  picture?: string | null;
}>();

const { t } = useI18n();

const fragments = computed<ChatLine['fragments']>(() => [{
  type: 'text',
  text: props.text ?? t('dashboard.chat.identity.sample'),
  emote: null,
  cheermote: null,
  mention: null,
  linkPreview: null,
}]);
const lineVars = computed(() =>
  emoteVars({ fragments: fragments.value, messageType: 'text' }, chatDisplayDefaults));
const nameColor = computed(() =>
  shownNameColor(props.color, chatDisplayDefaults.nameColors));
</script>

<template>
  <div
    class="rounded-lg border bg-muted/40 p-3 text-sm leading-(--line-h)"
    :style="lineVars"
  >
    <p class="wrap-anywhere">
      <span data-line-head class="me-2 inline-flex h-(--line-h) items-center gap-2 align-top">
        <img
          v-if="picture"
          data-test="picture"
          :src="picture"
          alt=""
          class="size-5 flex-none rounded-full"
        />
        <span v-if="badges.length > 0" class="flex items-center gap-1">
          <img
            v-for="badge in badges"
            :key="badge.key"
            data-badge
            :src="badge.src"
            :alt="badge.title ?? badge.setId"
            class="size-4 flex-none"
          />
        </span>
        <span class="font-semibold" data-test="name" :style="{ color: nameColor }">{{ name }}</span>
      </span>
      <ChatFragments :fragments="fragments" :display="chatDisplayDefaults" :me="null" />
    </p>
  </div>
</template>
