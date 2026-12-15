<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One saved widget setting, read out in the look of its value: a switch for on or off, a swatch for a color,
// chips for a list. The prototype changes nothing, so every look is a readout, not a control.
import { Badge } from '@/components/ui/badge';
import { Switch } from '@/components/ui/switch';

import type { SettingReadout } from './settingRows';

defineProps<{
  setting: SettingReadout;
}>();
</script>

<template>
  <div class="flex min-h-8 items-center gap-3 text-sm" :data-ve-setting="setting.key">
    <span class="min-w-0 flex-1 truncate text-muted-foreground" :title="setting.label">{{ setting.label }}</span>
    <Switch
      v-if="setting.look === 'switch'"
      size="sm"
      :model-value="setting.on"
      :aria-label="setting.label"
      aria-readonly="true"
      disabled
    />
    <span v-else-if="setting.look === 'color'" class="flex items-center gap-2 font-mono text-xs">
      <span
        class="size-4 shrink-0 rounded-xs border border-border"
        :style="{ backgroundColor: setting.color }"
        aria-hidden="true"
        data-ve-swatch
      />
      {{ setting.color }}
    </span>
    <span v-else-if="setting.look === 'chips'" class="flex min-w-0 flex-wrap justify-end gap-1">
      <!-- list-order: the chips show the saved list in the order the person gave it -->
      <Badge v-for="(item, index) in setting.items" :key="`${index}-${item}`" variant="secondary" data-ve-chip>
        {{ item }}
      </Badge>
    </span>
    <span v-else class="min-w-0 truncate text-right text-foreground tabular-nums" :title="setting.text">
      {{ setting.text }}
    </span>
  </div>
</template>
