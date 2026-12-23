<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Who redeemed what, as one translated sentence: Dutch puts the reward inside the verb.
import type { ChatLine } from '@/api/chat';

import { lineMutedText } from '../lineTone';
import EventPerson from './EventPerson.vue';

defineProps<{ line: ChatLine; title: string }>();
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
      <EventPerson :line="line" class="text-foreground" />
    </template>
    <template #reward>
      <strong data-event-title data-redemption-title class="font-medium text-foreground">{{ title }}</strong>
    </template>
  </i18n-t>
</template>
