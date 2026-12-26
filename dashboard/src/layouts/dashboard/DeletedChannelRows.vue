<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The deleted channels a person can bring back, and what went wrong when they cannot.
import DeletedChannelNotice from '@/components/layout/DeletedChannelNotice.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import type { RestoreOffer } from '@/composables/useRestoreOffer';

// Primary only where the restore is the task of the page: above another page, that page has its own primary button.
defineProps<{ offer: RestoreOffer; primary?: boolean }>();
</script>

<template>
  <div class="grid w-full gap-3 text-left">
    <InlineNotice v-if="offer.isFailed.value" tone="error">
      {{ $t('frame.channel.deleted.loadFailed') }}
      <template #action>
        <Button data-retry variant="outline" size="sm" @click="offer.retry()">
          {{ $t('common.flow.retry') }}
        </Button>
      </template>
    </InlineNotice>
    <RowGroup v-else>
      <DeletedChannelNotice
        v-for="row in offer.rows.value"
        :key="row.id"
        :name="row.displayName"
        :permanent-after="row.permanentAfter ?? ''"
        :paid-plan="row.paidPlan"
        :busy="offer.isBusy.value"
        :primary="primary && offer.rows.value.length === 1"
        @restore="offer.restore(row.id)"
      />
    </RowGroup>
    <InlineNotice v-if="offer.error.value" tone="error" compact>{{ offer.error.value }}</InlineNotice>
  </div>
</template>
