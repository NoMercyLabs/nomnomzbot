<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Two ways to pair a device. The device asks you: ApproveDeviceForm takes the code it shows.
// You ask the device: name it, make a code, and type that code into the device.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useMintPairingCode, type PairingCode } from '@/api/automationTokens';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useTime } from '@/composables/useTime';

import ApproveDeviceForm from './ApproveDeviceForm.vue';
import NewKeySteps from './NewKeySteps.vue';
import { useKeyRefusal, useStepPicks } from './useKeySteps';

const { t } = useI18n();
const time = useTime();
const mint = useMintPairingCode();

const label = ref('');
const code = ref<PairingCode | undefined>(undefined);
const { picks, waitReason } = useStepPicks(() => null);
const {
  formError,
  stepsError,
  clear,
  show,
} = useKeyRefusal();

const offReason = computed(() =>
  label.value.trim() === ''
    ? t('common.off.fillIn')
    : waitReason.value);

async function makeCode(): Promise<void> {
  const allowedSteps = picks.value;

  clear();

  try {
    code.value = await mint.mutateAsync({
      deviceLabel: label.value.trim(),
      scopes: [],
      allowedSteps,
    });
  } catch (failure) {
    show(failure as Error, allowedSteps);
  }
}
</script>

<template>
  <PanelCard
    data-panel="pairing"
    pad
    :title="$t('dashboard.settings.apiDevices.pairing.title')"
    :description="$t('dashboard.settings.apiDevices.pairing.description')"
  >
    <!-- Both forms inherit text-balance, so no wrapped text ends on a lone word. -->
    <div class="grid gap-6 text-balance md:grid-cols-2">
      <form class="grid content-start gap-2" @submit.prevent="makeCode">
        <h3 class="text-sm font-semibold">{{ $t('dashboard.settings.apiDevices.pairing.mint.title') }}</h3>
        <Input
          v-model="label"
          data-field="device-label"
          maxlength="80"
          :placeholder="$t('dashboard.settings.apiDevices.pairing.mint.placeholder')"
        />
        <NewKeySteps v-model="picks" :error="stepsError" />
        <Button
          data-mint
          type="submit"
          variant="outline"
          :loading="mint.isPending.value"
          :disabled-reason="offReason"
        >
          {{ $t('dashboard.settings.apiDevices.pairing.mint.action') }}
        </Button>
        <InlineNotice v-if="formError" tone="error" compact>{{ formError }}</InlineNotice>
        <p v-if="code" data-pair-code class="text-sm">
          <span class="font-mono text-lg tracking-widest">{{ code.code }}</span>
          <span class="block text-muted-foreground">
            {{ $t('dashboard.settings.apiDevices.pairing.mint.expires', { time: time.timeSeconds(code.expiresAt) }) }}
          </span>
        </p>
      </form>
      <ApproveDeviceForm />
    </div>
  </PanelCard>
</template>
