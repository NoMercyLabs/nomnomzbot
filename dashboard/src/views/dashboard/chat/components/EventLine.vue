<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A channel event in the chat feed: a header that names the event, then who did what and how much, with the
// amounts set apart and the chatter's own words under it. Its level sets how loud the line is.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChatLine } from '@/api/chat';
import { useRewards } from '@/api/rewards';
import UserName from '@/components/layout/UserName.vue';
import { formatLength } from '@/lib/time';

import type { ChatDisplay } from '../chatDisplay';
import { emoteVars } from '../chatDisplay';
import type { ChatEvent, EventAmount } from '../chatEvents';
import ChatFragments from './ChatFragments.vue';
import ChatLineFrame from './ChatLineFrame.vue';

const props = defineProps<{
  line: ChatLine;
  event: ChatEvent;
  display: ChatDisplay;
  me?: string | null;
  compact?: boolean;
  // The viewer chat reads no reward list: only the streamer's people may.
  viewer?: boolean;
}>();

const { t, te, locale } = useI18n();

const rewards = useRewards(() =>
  props.event.kind === 'redemption' && !props.viewer
    ? props.line.channelId
    : null);

// A custom reward's own color and picture, when the streamer gave it one.
const reward = computed(() =>
  rewards.data.value?.find((item) =>
    item.title === props.line.redemption?.title) ?? null);

const verbKey = computed<string>(() =>
  `dashboard.chat.event.verb.${props.event.kind}`);

// Twitch's own words carry the amounts of the notices the bot gets no fields for (a bits badge, a charity gift).
const systemWords = computed<string | null>(() =>
  props.event.amounts.length === 0 && !te(verbKey.value)
    ? (props.line.systemText ?? null)
    : null);

function amountWords(amount: EventAmount): string {
  if (amount.key === 'seconds')
    return formatLength(Number(amount.value), locale.value);

  if (amount.key === 'tier')
    return t('dashboard.chat.event.amount.tier', { tier: amount.value });

  return t(`dashboard.chat.event.amount.${amount.key}`, { count: Number(amount.value) });
}

const amounts = computed<string[]>(() =>
  props.event.amounts.map(amountWords));

const cost = computed<string | null>(() => {
  const redemption = props.line.redemption;

  if (!redemption)
    return null;

  const amount = redemption.cost.toLocaleString(locale.value);

  return t(`dashboard.chat.redemption.cost.${redemption.costUnit}`, { amount });
});

const title = computed<string | null>(() =>
  props.event.title ?? props.line.redemption?.title ?? null);

const messageStyle = computed(() =>
  emoteVars(props.line, props.display));
</script>

<template>
  <ChatLineFrame
    :data-line-id="line.id"
    data-event-line
    :data-event-kind="event.kind"
    :data-event-level="event.level"
    :display="display"
    :timestamp="line.timestamp"
    :tone="event.tone"
    :level="event.level"
    :tint="reward?.backgroundColor"
    :compact="compact"
  >
    <template #icon>
      <img
        v-if="reward?.imageUrl"
        data-reward-image
        :src="reward.imageUrl"
        alt=""
        class="size-4 rounded-xs"
      />
      <component :is="event.icon" v-else :class="event.level === 'loud' ? 'size-5' : 'size-4'" />
    </template>
    <template #label>
      {{ $t(`dashboard.chat.event.kind.${event.kind}`) }}
    </template>
    <p class="wrap-anywhere">
      <UserName v-if="line.displayName" :user-id="line.userId" :name="line.displayName" />
      <span v-if="te(verbKey)" data-event-verb class="ms-1 text-muted-foreground">{{ $t(verbKey) }}</span>
      <strong v-if="event.recipient" data-event-recipient class="ms-1 font-medium">{{ event.recipient }}</strong>
      <strong v-if="title" data-event-title class="ms-1 font-medium">{{ title }}</strong>
      <span
        v-for="(words, index) in amounts"
        :key="index"
        data-event-amount
        class="ms-1.5 font-semibold tabular-nums text-foreground"
      >{{ words }}</span>
      <span v-if="cost" data-event-amount class="ms-1.5 tabular-nums text-muted-foreground">{{ cost }}</span>
      <span v-if="systemWords" data-event-system class="ms-1 text-muted-foreground">{{ systemWords }}</span>
      <span
        v-if="line.message"
        data-event-message
        class="block"
        :style="messageStyle"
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
