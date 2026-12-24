<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Tells the streamer that the hosted bot does not dial this address, and offers the bridge in one click.
// The OBS page and the VTube Studio page both show it.
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';

defineProps<{
  app: string;
  address: string;
  pending: boolean;
  mayFix: boolean;
}>();

defineEmits<{ bridge: [] }>();
</script>

<template>
  <InlineNotice
    tone="error"
    data-address-refused
    :title="$t('dashboard.obs.addressRefused.title', { app, address })"
  >
    {{ $t('dashboard.obs.addressRefused.body', { app }) }}
    <template v-if="mayFix" #action>
      <Button
        data-use-bridge
        type="button"
        variant="outline"
        size="sm"
        :disabled="pending"
        @click="$emit('bridge')"
      >
        {{ $t('dashboard.obs.addressRefused.useBridge') }}
      </Button>
    </template>
  </InlineNotice>
</template>
