<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The dashboard of a person with no channel and none to bring back. The bot does not say whether there ever was
// one, so the words are true for both: a viewer, and an owner whose time to restore is over.
import { useI18n } from 'vue-i18n';
import UserCircle from '~icons/nnz/user-circle';

import { Button } from '@/components/ui/button';
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from '@/components/ui/empty';

const { t } = useI18n();
</script>

<template>
  <div
    data-slot="no-channel"
    class="flex min-h-0 flex-1 items-center justify-center overflow-y-auto p-6"
  >
    <Empty class="p-0">
      <EmptyHeader>
        <EmptyMedia variant="icon"><UserCircle aria-hidden="true" /></EmptyMedia>
        <EmptyTitle>{{ t('frame.channel.nothingLeft.title') }}</EmptyTitle>
        <EmptyDescription>{{ t('frame.channel.nothingLeft.description') }}</EmptyDescription>
      </EmptyHeader>
      <EmptyContent>
        <Button as-child>
          <RouterLink to="/me">{{ t('frame.channel.nothingLeft.open') }}</RouterLink>
        </Button>
      </EmptyContent>
    </Empty>
  </div>
</template>
