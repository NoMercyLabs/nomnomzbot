<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One spam-defense knob: its name, what it does and what moving it costs on the left, its control on the right.
// A knob the engine does not read yet carries a badge and the reason, so the page never claims an effect it lacks.
import { ref } from 'vue';

import { Badge } from '@/components/ui/badge';
import { FieldError } from '@/components/ui/field';
import { useTouchedField } from '@/composables/useTouched';

const props = defineProps<{
  settingKey: string;
  label: string;
  explanation: string;
  cost: string;
  inactiveBadge?: string;
  inactiveReason?: string;
  invalidText?: string;
}>();

// The row is the field of its control: the box is marked wrong and read out with the line under the row's name.
const root = ref<HTMLElement | null>(null);
const { errorId } = useTouchedField(root, () => undefined, () =>
  props.invalidText || undefined);
</script>

<template>
  <div ref="root" data-spam-setting :data-setting="settingKey" class="flex items-start gap-4 px-(--row-pad-x) py-3 max-md:flex-col max-md:gap-2">
    <div class="min-w-0 flex-1">
      <div class="flex flex-wrap items-center gap-2">
        <span class="text-sm font-medium wrap-break-word">{{ label }}</span>
        <Badge v-if="inactiveBadge" variant="secondary" data-inactive>{{ inactiveBadge }}</Badge>
      </div>
      <p class="text-sm text-muted-foreground">{{ explanation }}</p>
      <p class="text-sm text-muted-foreground">{{ cost }}</p>
      <p v-if="inactiveReason" class="text-sm text-muted-foreground">{{ inactiveReason }}</p>
      <FieldError v-if="invalidText" :id="errorId" data-invalid>{{ invalidText }}</FieldError>
    </div>
    <div class="flex shrink-0 items-center gap-2 md:w-40 md:justify-end">
      <slot />
    </div>
  </div>
</template>
