<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The two facts of the OBS link, worded one way on the OBS page and on Integrations: does OBS
// answer, and is the browser-source bridge connected. A failed status read says how old it is.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import DateTime from '@/components/layout/DateTime.vue';
import { ensureWords } from '@/i18n';

import type { Health } from '../obsHealth';
import { obsWords } from '../obsWords';

const props = defineProps<{
  link: Health;
  // The address or the reason the connection failed, where the viewer may see it.
  linkMeta?: string;
  // Null for a viewer who may not read the bridge.
  bridge: Health | null;
  bridgeCount: number;
  staleSince: number | null;
}>();

const { t } = useI18n();

// The Integrations page does not load the OBS words with its route.
void ensureWords(obsWords);

const bridgeDetail = computed<string>(() =>
  props.bridge
    ? t(`dashboard.obs.${props.bridge.reason}`, { count: props.bridgeCount })
    : '',
);
</script>

<template>
  <p class="flex min-w-0 items-center gap-2 text-sm">
    <span data-obs-dot="connection" class="dot" :class="link.dot" aria-hidden="true" />
    <span class="font-medium">{{ $t('dashboard.obs.connection.obs') }}</span>
    <span class="text-muted-foreground">{{ $t(`dashboard.obs.${link.reason}`) }}</span>
    <span v-if="linkMeta" data-obs-link-meta class="truncate text-muted-foreground tabular-nums">
      {{ linkMeta }}
    </span>
  </p>
  <p v-if="bridge" class="flex min-w-0 items-center gap-2 text-sm">
    <span data-obs-dot="bridge" class="dot" :class="bridge.dot" aria-hidden="true" />
    <span class="font-medium">{{ $t('dashboard.obs.bridge.title') }}</span>
    <span class="text-muted-foreground">{{ bridgeDetail }}</span>
  </p>
  <p v-if="staleSince !== null" data-obs-stale class="text-sm text-muted-foreground">
    {{ $t('dashboard.obs.connection.stale') }}
    <DateTime :value="staleSince" variant="relative" live />
  </p>
</template>
