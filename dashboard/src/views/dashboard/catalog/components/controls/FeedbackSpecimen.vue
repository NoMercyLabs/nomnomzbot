<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// What tells a person how work goes. A toast comes from a button, since it does not stand on a page.
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { Button } from '@/components/ui/button';
import { Progress } from '@/components/ui/progress';
import { Skeleton } from '@/components/ui/skeleton';
import { Spinner } from '@/components/ui/spinner';

import type { ControlState } from './families';

const props = defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();

function showToast(): void {
  const words: string = t('dashboard.catalog.controls.demo.text');

  switch (props.state) {
    case 'error':
      toast.error(words);
      break;
    case 'busy':
      toast.loading(words, { duration: 4000 });
      break;
    default:
      toast.success(words);
  }
}
</script>

<template>
  <Progress
    v-if="family === 'progress'"
    :model-value="40"
    :label="t('dashboard.catalog.controls.demo.label')"
  />
  <Skeleton v-else-if="family === 'skeleton'" class="h-9 w-full" />
  <Button v-else-if="family === 'sonner'" variant="outline" @click="showToast">
    {{ t('dashboard.catalog.controls.demo.show') }}
  </Button>
  <Spinner v-else-if="family === 'spinner'" />
</template>
