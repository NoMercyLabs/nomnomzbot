<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The page of a person whose only channel is deleted: which channel, until when, and the button that brings it back.
import { useI18n } from 'vue-i18n';
import { useRouter } from 'vue-router';
import AlertTriangle from '~icons/nnz/alert-triangle';
import RotateLeft from '~icons/nnz/rotate-left';

import { signOut } from '@/api/auth';
import { Button } from '@/components/ui/button';
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from '@/components/ui/empty';
import type { RestoreOffer } from '@/composables/useRestoreOffer';

import DeletedChannelRows from './DeletedChannelRows.vue';

defineProps<{ offer: RestoreOffer }>();

const { t } = useI18n();
const router = useRouter();

async function leave(): Promise<void> {
  await signOut();
  await router.push('/');
}
</script>

<template>
  <div
    data-slot="deleted-channel-offer"
    class="flex min-h-0 flex-1 items-center justify-center overflow-y-auto p-6"
  >
    <!-- Without the list it is not known that anything was deleted, so this page does not say so. -->
    <Empty v-if="offer.isFailed.value" class="p-0">
      <EmptyHeader>
        <EmptyMedia variant="icon"><AlertTriangle aria-hidden="true" /></EmptyMedia>
        <EmptyTitle role="alert">{{ t('frame.channel.deleted.loadFailed') }}</EmptyTitle>
        <EmptyDescription>{{ t('frame.channel.deleted.loadFailedHelp') }}</EmptyDescription>
      </EmptyHeader>
      <EmptyContent>
        <Button data-retry @click="offer.retry()">{{ t('common.flow.retry') }}</Button>
        <Button variant="ghost" @click="leave">{{ t('frame.channel.deleted.signOut') }}</Button>
      </EmptyContent>
    </Empty>
    <Empty v-else class="p-0">
      <EmptyHeader>
        <EmptyMedia variant="icon"><RotateLeft aria-hidden="true" /></EmptyMedia>
        <EmptyTitle>{{ t('frame.channel.deleted.offerTitle') }}</EmptyTitle>
        <EmptyDescription>{{ t('frame.channel.deleted.offerDescription') }}</EmptyDescription>
      </EmptyHeader>
      <EmptyContent>
        <DeletedChannelRows :offer="offer" primary />
        <Button variant="ghost" @click="leave">{{ t('frame.channel.deleted.signOut') }}</Button>
      </EmptyContent>
    </Empty>
  </div>
</template>
