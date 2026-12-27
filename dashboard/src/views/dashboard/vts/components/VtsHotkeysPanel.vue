<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Load a model, or fire one hotkey of the loaded model. Trigger is the one primary action; Load is outline.
import { ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useVtsControl, type VtsModelInventory } from '@/api/vts';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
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
import { toastSuccess } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { namesStopStream } from '@/lib/stopStreamName';

import { toastVtsError } from '../vtsToast';

const props = defineProps<{
  inventory: VtsModelInventory | null | undefined;
  panelState: PanelState;
  error?: Error | null;
  offline: boolean;
}>();

defineEmits<{ retry: [] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const control = useVtsControl(channelId);

const modelId = ref<string>('');
const hotkeyId = ref<string>('');

function loadModel(): void {
  control.mutate(
    { requestType: 'ModelLoadRequest', payload: { modelID: modelId.value } },
    { onError: toastVtsError },
  );
}

type Press = { id: string; name: string };

const stopping = ref<Press | null>(null);

function send(press: Press): void {
  control.mutate(
    { requestType: 'HotkeyTriggerRequest', payload: { hotkeyID: press.id } },
    {
      onSuccess: () => toastSuccess(t('dashboard.vts.hotkeys.fired', { name: press.name })),
      onError: toastVtsError,
      onSettled: () => {
        stopping.value = null;
      },
    },
  );
}

// A press is immediate; only a hotkey whose name says it ends the stream asks first.
function trigger(): void {
  const found = props.inventory?.hotkeys.find((hotkey) => hotkey.id === hotkeyId.value);

  if (!found) return;

  const press = { id: found.id, name: found.name } as const satisfies Press;

  if (namesStopStream(press.name)) {
    stopping.value = press;
  } else {
    send(press);
  }
}

function setStoppingOpen(open: boolean): void {
  if (!open) {
    stopping.value = null;
  }
}
</script>

<template>
  <PanelCard
    pad
    :title="$t('dashboard.vts.hotkeys.title')"
    :state="offline ? 'empty' : panelState"
    :empty-text="$t('dashboard.vts.offline')"
    :error-text="$t('dashboard.vts.hotkeys.loadError')"
    :error="error"
    @retry="$emit('retry')"
  >
    <div class="grid gap-3">
      <div class="grid gap-1 text-sm text-muted-foreground">
        {{ $t("dashboard.vts.hotkeys.model") }}
        <div class="flex gap-2">
          <Select v-model="modelId">
            <SelectTrigger
              data-vts-model
              :aria-label="$t('dashboard.vts.hotkeys.model')"
              class="w-full"
            >
              <SelectValue :placeholder="$t('dashboard.vts.hotkeys.pickModel')" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem v-for="model in inventory?.models" :key="model.id" :value="model.id">
                {{ model.name }}
              </SelectItem>
            </SelectContent>
          </Select>
          <Button
            v-if="can('vts:control')"
            data-vts-load-model
            type="button"
            variant="outline"
            :disabled="control.isPending.value"
            :loading="control.isPending.value && control.variables.value?.requestType === 'ModelLoadRequest'"
            :disabled-reason="modelId === '' ? $t('common.off.pick') : undefined"
            @click="loadModel"
          >
            {{ $t("dashboard.vts.hotkeys.load") }}
          </Button>
        </div>
      </div>
      <div class="grid gap-1 text-sm text-muted-foreground">
        {{ $t("dashboard.vts.hotkeys.hotkey") }}
        <div class="flex gap-2">
          <Select v-model="hotkeyId">
            <SelectTrigger
              data-vts-hotkey
              :aria-label="$t('dashboard.vts.hotkeys.hotkey')"
              class="w-full"
            >
              <SelectValue :placeholder="$t('dashboard.vts.hotkeys.pickHotkey')" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem v-for="hotkey in inventory?.hotkeys" :key="hotkey.id" :value="hotkey.id">
                {{ hotkey.name }}
              </SelectItem>
            </SelectContent>
          </Select>
          <Button
            v-if="can('vts:control')"
            data-vts-trigger
            type="button"
            :disabled="control.isPending.value"
            :loading="control.isPending.value && control.variables.value?.requestType === 'HotkeyTriggerRequest'"
            :disabled-reason="hotkeyId === '' ? $t('common.off.pick') : undefined"
            @click="trigger"
          >
            {{ $t("dashboard.vts.hotkeys.trigger") }}
          </Button>
        </div>
      </div>
    </div>
  </PanelCard>

  <ConfirmDialog
    :open="stopping !== null"
    :title="$t('dashboard.vts.hotkeys.stopStream.title')"
    :description="$t('dashboard.vts.hotkeys.stopStream.description', { name: stopping?.name ?? '' })"
    :action="$t('dashboard.vts.hotkeys.stopStream.action')"
    :pending="control.isPending.value"
    @update:open="setStoppingOpen"
    @confirm="stopping && send(stopping)"
  />
</template>
