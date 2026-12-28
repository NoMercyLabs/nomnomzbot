<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The status strip in the Display drawer: the strip on or off, and under it, folded, one box per kind.
// The connection state is not in the list: it always shows while the strip is on.
import ChevronDown from '~icons/nnz/chevron-down';

import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';

import type { ChatDisplay } from '../chatDisplay';
import { switchableKinds, type StatusKind } from '../statusStrip';

const display = defineModel<ChatDisplay>({ required: true });

function setStrip(on: boolean): void {
  display.value = { ...display.value, statusStrip: on };
}

function setKind(kind: StatusKind, shown: boolean | 'indeterminate'): void {
  const others = display.value.statusHidden.filter((hidden) =>
    hidden !== kind);
  const statusHidden = shown === true
    ? others
    : [...others, kind];

  display.value = { ...display.value, statusHidden };
}
</script>

<template>
  <section data-status-settings class="grid gap-1">
    <RowGroup>
      <SettingRow
        data-option="statusStrip"
        :title="$t('dashboard.chat.strip.setting')"
        :description="$t('dashboard.chat.strip.settingHelp')"
        :model-value="display.statusStrip"
        @update:model-value="setStrip"
      />
      <Collapsible v-if="display.statusStrip">
        <CollapsibleTrigger as-child>
          <Button data-status-kinds-toggle variant="ghost" size="sm" class="group w-full justify-between">
            {{ $t('dashboard.chat.strip.kinds') }}
            <ChevronDown class="size-4 transition-transform group-data-[state=open]:rotate-180" aria-hidden="true" />
          </Button>
        </CollapsibleTrigger>
        <CollapsibleContent class="grid gap-0.5 px-(--row-pad-x) pb-2">
          <label
            v-for="kind in switchableKinds"
            :key="kind"
            :data-status-kind="kind"
            class="flex min-h-9 cursor-pointer items-center gap-2 text-sm"
          >
            <Checkbox
              :model-value="!display.statusHidden.includes(kind)"
              @update:model-value="setKind(kind, $event)"
            />
            {{ $t(`dashboard.chat.strip.name.${kind}`) }}
          </label>
        </CollapsibleContent>
      </Collapsible>
    </RowGroup>
  </section>
</template>
