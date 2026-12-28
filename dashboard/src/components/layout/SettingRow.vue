<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A setting: title and help on the left, a Switch on the right. The whole row is one label,
// so a press anywhere on it toggles the switch.
// A readonly row (the person may see the setting, not change it) shows the state as a badge.
import { useId } from 'vue';

import { Checkbox } from '@/components/ui/checkbox';
import { Switch } from '@/components/ui/switch';

import EnabledState from './EnabledState.vue';
import RowText from './RowText.vue';

withDefaults(
  defineProps<{
    title: string;
    description?: string;
    hint?: string;
    info?: string;
    disabled?: boolean;
    readonly?: boolean;
    // The value waits for the Save of its form, so it is a checkbox: a switch saves at once.
    waits?: boolean;
  }>(),
  {
    description: undefined,
    hint: undefined,
    info: undefined,
    disabled: false,
    readonly: false,
    waits: false,
  },
);

const checked = defineModel<boolean>({ default: false });
const titleId = useId();
</script>

<template>
  <div
    v-if="readonly"
    data-slot="setting-row"
    class="flex min-h-(--row-h) items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-(--row-pad-y)"
  >
    <span class="min-w-0 flex-1">
      <RowText
        :title="title"
        :title-id="titleId"
        :description="description"
        :hint="hint"
        :info="info"
      />
    </span>
    <EnabledState :enabled="checked" />
  </div>
  <label
    v-else
    data-slot="setting-row"
    class="flex min-h-(--row-h) items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-(--row-pad-y)"
    :class="disabled ? 'cursor-not-allowed opacity-50' : 'cursor-pointer hover:bg-foreground/5'"
  >
    <span class="min-w-0 flex-1">
      <RowText
        :title="title"
        :title-id="titleId"
        :description="description"
        :hint="hint"
        :info="info"
      />
    </span>
    <slot name="action" />
    <component
      :is="waits ? Checkbox : Switch"
      v-model="checked"
      :disabled="disabled"
      :aria-labelledby="titleId"
    />
  </label>
</template>
