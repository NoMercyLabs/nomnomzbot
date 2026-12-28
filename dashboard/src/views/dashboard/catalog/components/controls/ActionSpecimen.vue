<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The controls a person presses to do something.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { Toggle } from '@/components/ui/toggle';

import { lookOf, type ControlState } from './families';

const props = defineProps<{ family: string; state: ControlState }>();

const { t } = useI18n();
const look = computed(() => lookOf(props.state));
const options = computed(() => [
  {
    value: 'first',
    label: t('dashboard.catalog.controls.demo.first'),
  },
  {
    value: 'second',
    label: t('dashboard.catalog.controls.demo.second'),
  },
]);
</script>

<template>
  <Button
    v-if="family === 'button'"
    :data-focus-shown="look['data-focus-shown']"
    :disabled-reason="state === 'off' ? t('dashboard.catalog.controls.demo.offReason') : undefined"
    :loading="state === 'busy'"
  >
    {{ t('dashboard.catalog.controls.demo.action') }}
  </Button>
  <Toggle v-else-if="family === 'toggle'" variant="outline" v-bind="look">
    {{ t('dashboard.catalog.controls.demo.action') }}
  </Toggle>
  <!-- A page draws a group only through a layout block; keyboard focus lands on the chosen option. -->
  <div v-else-if="family === 'toggle-group'" :data-focus-shown="look['data-focus-shown']">
    <SegmentedControl
      :label="t('dashboard.catalog.controls.demo.choice')"
      model-value="first"
      :options="options"
      :disabled="look.disabled"
    />
  </div>
</template>
