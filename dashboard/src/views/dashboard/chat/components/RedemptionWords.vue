<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who redeemed what for how much, as one translated sentence: Dutch puts the reward inside the verb.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { ChatLine } from '@/api/chat';

import type { ChatDisplay } from '../chatDisplay';
import { lineMutedText } from '../lineTone';
import EventPerson from './EventPerson.vue';

type Redemption = NonNullable<ChatLine['redemption']>;

const props = defineProps<{
  line: ChatLine;
  redemption: Redemption;
  display: ChatDisplay;
}>();

const { t, te, locale } = useI18n();

// Twitch's fixed reward and Power-up types have a name here; a streamer's own title shows as written.
const fixedKinds = new Set<Redemption['kind']>(['automatic_reward', 'power_up']);

const title = computed<string>(() => {
  const key = `dashboard.chat.redemption.types.${props.redemption.title}`;

  return fixedKinds.has(props.redemption.kind) && te(key)
    ? t(key)
    : props.redemption.title;
});

const cost = computed<string>(() => {
  const amount = props.redemption.cost.toLocaleString(locale.value);

  return t(`dashboard.chat.redemption.cost.${props.redemption.costUnit}`, { amount });
});
</script>

<template>
  <i18n-t
    keypath="dashboard.chat.redemption.sentence"
    scope="global"
    tag="span"
    data-event-verb
    :class="lineMutedText"
  >
    <template #name>
      <EventPerson :line="line" :display="display" class="text-foreground" />
    </template>
    <template #reward>
      <strong data-event-title data-redemption-title class="font-medium text-foreground">{{ title }}</strong>
    </template>
    <template #cost>
      <span data-event-amount data-redemption-cost class="tabular-nums whitespace-nowrap">{{ cost }}</span>
    </template>
  </i18n-t>
</template>
