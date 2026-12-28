<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Turn one expression of the loaded model on or off. Activate is the one primary action.
import { ref } from 'vue';

import { useVtsControl, type VtsModelInventory } from '@/api/vts';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import { Button } from '@/components/ui/button';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import { toastVtsError } from '../vtsToast';

defineProps<{
  inventory: VtsModelInventory | null | undefined;
  panelState: PanelState;
  error?: Error | null;
  offline: boolean;
}>();

defineEmits<{ retry: [] }>();

const { channelId } = useCurrentChannel();
const { can } = useCan();
const control = useVtsControl(channelId);
const expression = ref<string>('');

function set(active: boolean): void {
  control.mutate(
    {
      requestType: 'ExpressionActivationRequest',
      payload: { expressionFile: expression.value, active },
    },
    { onError: toastVtsError },
  );
}
</script>

<template>
  <PanelCard
    pad
    :title="$t('dashboard.vts.expressions.title')"
    :state="offline ? 'empty' : panelState"
    :empty-text="$t('dashboard.vts.offline')"
    :error-text="$t('dashboard.vts.expressions.loadError')"
    :error="error"
    @retry="$emit('retry')"
  >
    <div class="grid gap-1 text-sm text-muted-foreground">
      {{ $t("dashboard.vts.expressions.expression") }}
      <div class="flex gap-2">
        <Select v-model="expression">
          <SelectTrigger
            data-vts-expression
            :aria-label="$t('dashboard.vts.expressions.expression')"
            class="w-full"
          >
            <SelectValue :placeholder="$t('dashboard.vts.expressions.pick')" />
          </SelectTrigger>
          <SelectContent>
            <SelectItem v-for="file in inventory?.expressions" :key="file" :value="file">
              {{ file }}
            </SelectItem>
          </SelectContent>
        </Select>
        <Button
          v-if="can('vts:control')"
          data-vts-deactivate
          type="button"
          variant="outline"
          :disabled="control.isPending.value"
          :loading="control.isPending.value && control.variables.value?.payload.active === false"
          :disabled-reason="expression === '' ? $t('common.off.pick') : undefined"
          @click="set(false)"
        >
          {{ $t("dashboard.vts.expressions.deactivate") }}
        </Button>
        <Button
          v-if="can('vts:control')"
          data-vts-activate
          type="button"
          :disabled="control.isPending.value"
          :loading="control.isPending.value && control.variables.value?.payload.active === true"
          :disabled-reason="expression === '' ? $t('common.off.pick') : undefined"
          @click="set(true)"
        >
          {{ $t("dashboard.vts.expressions.activate") }}
        </Button>
      </div>
    </div>
  </PanelCard>
</template>
