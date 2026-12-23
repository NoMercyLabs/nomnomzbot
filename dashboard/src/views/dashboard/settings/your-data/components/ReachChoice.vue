<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How far an opt-out, or its undoing, reaches: the channel in view, or every channel.
import type { OptOutReach } from '@/api/yourData';
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group';

const reach = defineModel<OptOutReach>({ required: true });

const choices = ['channel', 'every'] as const satisfies readonly OptOutReach[];
</script>

<template>
  <RadioGroup v-model="reach" :aria-label="$t('dashboard.settings.yourData.optOut.reach.label')">
    <label v-for="choice in choices" :key="choice" class="flex cursor-pointer items-start gap-3">
      <RadioGroupItem :value="choice" :data-reach="choice" class="mt-0.5" />
      <span class="grid gap-0.5">
        <span class="text-sm font-medium">
          {{ $t(`dashboard.settings.yourData.optOut.reach.${choice}`) }}
        </span>
        <span class="text-sm text-muted-foreground">
          {{ $t(`dashboard.settings.yourData.optOut.reach.${choice}Help`) }}
        </span>
      </span>
    </label>
  </RadioGroup>
</template>
