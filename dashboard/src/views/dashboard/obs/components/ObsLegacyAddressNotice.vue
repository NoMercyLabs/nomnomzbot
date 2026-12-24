<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Tells the streamer that an OBS browser source still connects by the old address (the token in the URL
// query), and the day that address stops working. The OBS page and the VTS page both show it.
// The action slot holds the one fix, a new address; a page that cannot make one leaves it empty.
import DateTime from '@/components/layout/DateTime.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { ensureWords } from '@/i18n';

import { obsWords } from '../obsWords';

void ensureWords(obsWords);

defineProps<{ allowedUntil: string }>();
</script>

<template>
  <InlineNotice
    tone="warning"
    data-obs-legacy-address
    :title="$t('dashboard.obs.required.bridge.legacy.title')"
  >
    <i18n-t keypath="dashboard.obs.required.bridge.legacy.body" scope="global">
      <template #date>
        <DateTime :value="allowedUntil" variant="date" />
      </template>
    </i18n-t>
    <template v-if="$slots.action" #action>
      <slot name="action" />
    </template>
  </InlineNotice>
</template>
