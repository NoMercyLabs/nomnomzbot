<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One script in the list: its name, when it last ran, whether that run worked, and its on/off switch.
// The switch sits beside the pick button, not inside it, so a press on it never opens the script.
// A library never runs: its row shows the name code imports it by, and has no switch.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useSetScriptEnabled, type CodeScriptSummary } from '@/api/codeScripts';
import { useCan } from '@/composables/useCan';
import { useFormattedTime } from '@/composables/useTime';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Switch } from '@/components/ui/switch';

import { isLibrary, libraryImport } from './scriptKind';
import { useScriptPlanGate } from './useScriptPlanGate';

const props = defineProps<{ script: CodeScriptSummary; selected: boolean }>();

defineEmits<{ pick: [] }>();

const { t } = useI18n();
const { can } = useCan();
const setEnabled = useSetScriptEnabled();
const planGate = useScriptPlanGate();

// A plan without code scripts keeps a script off; switching one off stays possible.
const switchLocked = computed<boolean>(() => planGate.blocked.value && !props.script.isEnabled);

const ago = useFormattedTime(() => props.script.lastRanAt, 'relative', { live: true });
const detail = computed<string>(() => {
  if (isLibrary(props.script))
    return t('dashboard.scripts.library.row', { path: libraryImport(props.script.name) });

  const when = props.script.lastRanAt
    ? ago.value
    : '';

  if (props.script.lastRuntimeError)
    return t('dashboard.scripts.list.failedWhen', { when }).trim();

  return when
    ? t('dashboard.scripts.list.workedWhen', { when })
    : t('dashboard.scripts.list.neverRun');
});
const dotClass = computed<string>(() =>
  props.script.lastRuntimeError
    ? 'bg-destructive'
    : 'bg-success');

function toggle(isEnabled: boolean): void {
  setEnabled.mutate({ id: props.script.id, isEnabled });
}
</script>

<template>
  <div data-script-row>
    <SummaryRow
      pick
      :selected="selected"
      :aria-pressed="selected"
      :title="script.name"
      :detail="detail"
      @click="$emit('pick')"
    >
      <template v-if="script.lastRuntimeError || script.lastRanAt" #detail-lead>
        <span aria-hidden="true" class="size-2 flex-none rounded-full" :class="dotClass" />
      </template>
      <template v-if="can('code:script:author') && !isLibrary(script)" #trailing>
        <Switch
          :model-value="script.isEnabled"
          :disabled="switchLocked"
          :title="switchLocked ? planGate.reason.value : undefined"
          :aria-label="$t('dashboard.scripts.list.switchLabel', { name: script.name })"
          @update:model-value="toggle(Boolean($event))"
        />
      </template>
    </SummaryRow>
  </div>
</template>
