<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How many channels have a broken Twitch connection, with the way to the list that says why. The admin
// overview and the system page show it above everything else; the page that shows it hides it at zero.
import { RouterLink } from 'vue-router';

import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { usePlatformCan } from '@/composables/usePlatformCan';

import { adminPageKeys } from '../adminKeys';

defineProps<{ count: number }>();

const { can } = usePlatformCan();
</script>

<template>
  <InlineNotice tone="warning" data-broken-channels>
    {{ $t('dashboard.admin.brokenChannels.text', { count }) }}
    <template v-if="can(adminPageKeys['dashboard-admin-eventsub-health'])" #action>
      <Button as-child variant="outline" size="sm">
        <RouterLink :to="{ name: 'dashboard-admin-eventsub-health' }">
          {{ $t('dashboard.admin.brokenChannels.open') }}
        </RouterLink>
      </Button>
    </template>
  </InlineNotice>
</template>
