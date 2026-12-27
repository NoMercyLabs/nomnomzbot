<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A page the person may not read, explained where the page would be: the address and the sidebar stay, and the
// page opens by itself once the permission is given.
import { useI18n } from 'vue-i18n';
import Locked from '~icons/nnz/locked';

import { Button } from '@/components/ui/button';
import {
  Empty,
  EmptyContent,
  EmptyDescription,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from '@/components/ui/empty';

import { backEntry } from './navigation';
import { useNavigation } from './useNavigation';

const { t } = useI18n();
const { linkTo } = useNavigation();
const back = backEntry('back.dashboard');
</script>

<template>
  <div
    data-slot="page-no-access"
    class="flex min-h-0 flex-1 items-center justify-center overflow-y-auto p-6"
  >
    <Empty>
      <EmptyHeader>
        <EmptyMedia variant="icon"><Locked aria-hidden="true" /></EmptyMedia>
        <EmptyTitle>{{ t('frame.pageNoAccess.title') }}</EmptyTitle>
        <EmptyDescription>{{ t('frame.pageNoAccess.description') }}</EmptyDescription>
      </EmptyHeader>
      <EmptyContent>
        <Button as-child>
          <RouterLink :to="linkTo(back)">{{ t(`frame.nav.${back.label}`) }}</RouterLink>
        </Button>
      </EmptyContent>
    </Empty>
  </div>
</template>
