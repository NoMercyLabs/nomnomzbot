<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The way from a connection that is off or dead to the page that connects it.
import { RouterLink } from 'vue-router';

import { Button } from '@/components/ui/button';

defineProps<{ name: string; again: boolean }>();
</script>

<template>
  <Button as-child variant="outline" size="sm">
    <RouterLink
      v-if="again"
      :to="{ name: 'dashboard-settings-integrations' }"
      :aria-label="$t('dashboard.home.connections.reconnectLabel', { platform: name })"
    >
      {{ $t('common.connection.reconnect') }}
    </RouterLink>
    <RouterLink
      v-else
      :to="{ name: 'dashboard-settings-integrations' }"
      :aria-label="$t('dashboard.home.connections.connectLabel', { platform: name })"
    >
      {{ $t('dashboard.home.connections.connect') }}
    </RouterLink>
  </Button>
</template>
