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
import { capitalized } from '@/lib/text';

import type { ChatDisplay } from '../chatDisplay';
import { emoteVars } from '../chatDisplay';
import { hasPerson, type ChatEvent } from '../chatEvents';
import { lineMutedText } from '../lineTone';
import { useEventAmountWords } from '../useEventAmountWords';
import ChatFragments from './ChatFragments.vue';
import ChatLineFrame from './ChatLineFrame.vue';
import EventPerson from './EventPerson.vue';
import RedemptionWords from './RedemptionWords.vue';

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

const amountWords = useEventAmountWords();

const title = computed<string | null>(() =>
  props.event.title ?? props.line.redemption?.title ?? null);

const named = computed<boolean>(() =>
  hasPerson(props.event) || props.line.displayName !== '');

// The first word of the line is a capital, also when an amount leads it.
const amounts = computed<string[]>(() => {
  const amountLeads = !named.value && !title.value && !te(verbKey.value);

  return props.event.amounts.map((amount, index) => {
    const words = amountWords(amount);

    return amountLeads && index === 0
      ? capitalized(words)
      : words;
  });
});

const cost = computed<string | null>(() => {
  const redemption = props.line.redemption;

  if (!redemption)
    return null;

  const amount = redemption.cost.toLocaleString(locale.value);

  return t(`dashboard.chat.redemption.cost.${redemption.costUnit}`, { amount });
});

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
      <RedemptionWords v-if="line.redemption" :line="line" :title="title ?? ''" />
      <template v-else>
        <EventPerson v-if="named" :line="line" />
        <!-- The spaces are real text: a line may only break where it has one. -->
        {{ ' ' }}<span v-if="te(verbKey)" data-event-verb :class="lineMutedText">{{ $t(verbKey) }}</span>
        {{ ' ' }}<strong v-if="event.recipient" data-event-recipient class="font-medium">{{ event.recipient }}</strong>
        {{ ' ' }}<strong v-if="title" data-event-title class="font-medium">{{ title }}</strong>
      </template>
      <template v-for="(words, index) in amounts" :key="index">
        {{ ' ' }}<span
          data-event-amount
          class="font-semibold tabular-nums whitespace-nowrap text-foreground"
        >{{ words }}</span>
      </template>
      {{ ' ' }}<span v-if="cost" data-event-amount class="tabular-nums whitespace-nowrap" :class="lineMutedText">{{ cost }}</span>
      {{ ' ' }}<span v-if="systemWords" data-event-system :class="lineMutedText">{{ systemWords }}</span>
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
