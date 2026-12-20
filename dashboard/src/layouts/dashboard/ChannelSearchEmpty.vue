<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The empty line of a channel picker: "Searching" while the server is asked, "No channel found" once it answered.
import { useI18n } from 'vue-i18n';

import { Button } from '@/components/ui/button';
import { CommandEmpty } from '@/components/ui/command';

import { useChannelSearch } from './useChannelSearch';

const { t } = useI18n();
const { pending, failed, retry } = useChannelSearch();
</script>

<template>
  <CommandEmpty :role="failed && !pending ? 'alert' : 'status'">
    <template v-if="pending">{{ t('frame.channel.searching') }}</template>
    <template v-else-if="failed">
      {{ t('frame.channel.searchFailed') }}
      <Button variant="outline" size="sm" data-slot="channel-search-retry" @click="retry">
        {{ t('common.panel.retry') }}
      </Button>
    </template>
    <template v-else>{{ t('frame.channel.noMatch') }}</template>
  </CommandEmpty>
</template>
