<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
import { useProtectionStatus } from '@/api/protectionStatus';
import InlineNotice from '@/components/layout/InlineNotice.vue';

const props = defineProps<{ channelId: string | null }>();
const status = useProtectionStatus(() => props.channelId);
</script>

<template>
  <section class="grid gap-2" data-protection-status>
    <h3 class="text-sm font-semibold">{{ $t('dashboard.chat.modTools.protection.title') }}</h3>
    <p v-if="status.isPending.value" class="text-sm text-muted-foreground">
      {{ $t('dashboard.chat.modTools.protection.loading') }}
    </p>
    <InlineNotice v-else-if="status.isError.value" tone="error" compact>
      {{ $t('dashboard.chat.modTools.protection.loadFailed') }}
    </InlineNotice>
    <ul v-else class="grid gap-1">
      <li
        v-for="check in status.data.value?.checks ?? []"
        :key="`${check.key}-${check.platform ?? ''}`"
        :data-check="check.key"
        :data-state="check.state"
        class="grid gap-0.5"
      >
        <span class="text-sm" :class="check.state === 'ok' ? 'text-foreground' : 'font-medium text-destructive'">
          {{ $t(`dashboard.chat.modTools.protection.state.${check.state}`, { check: $t(`dashboard.chat.modTools.protection.check.${check.key}`) }) }}
        </span>
        <span v-if="check.state !== 'ok'" class="text-xs text-muted-foreground">{{ check.reason }}</span>
      </li>
    </ul>
  </section>
</template>
