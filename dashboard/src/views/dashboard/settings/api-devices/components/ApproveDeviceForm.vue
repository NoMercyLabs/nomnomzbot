<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Approves a device that shows a code, in two steps: look up what the device asks for, then approve exactly that.
// The name is what the device says about itself, so the text never states it as a fact.
import { computed, nextTick, ref, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import { useRoute } from 'vue-router';
import AlertTriangle from '~icons/nnz/alert-triangle';

import { useApproveDevice, usePendingDevice, type PendingDevice } from '@/api/automationTokens';
import { ApiError } from '@/api/errors';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useTime } from '@/composables/useTime';
import { claimError, errorText } from '@/lib/errors';

import NewKeySteps from './NewKeySteps.vue';
import { useKeyRefusal, useStepPicks } from './useKeySteps';

const { t } = useI18n();
const time = useTime();
const { channelId } = useCurrentChannel();
const look = usePendingDevice();
const approve = useApproveDevice(channelId);

// A device's approval link opens this page with its code (?code=).
const linkedCode = useRoute().query.code;
const userCode = ref(typeof linkedCode === 'string'
  ? linkedCode
  : '');
const device = ref<PendingDevice | undefined>(undefined);
const approved = ref(false);
const {
  formError: error,
  stepsError,
  clear,
  show,
} = useKeyRefusal();
const { picks, waitReason, reset } = useStepPicks(() => null);
const startsSteps = computed(() => device.value?.scopes.includes('invoke') === true);
const form = useTemplateRef<HTMLFormElement>('form');

const code = computed(() => userCode.value.trim());
const deviceName = computed(() =>
  [device.value?.deviceKind, device.value?.deviceName].filter(Boolean).join(': '));

function failsWith(failure: Error, serverCode: string): boolean {
  return failure instanceof ApiError && failure.serverCode === serverCode;
}

function reasonOf(failure: Error): string {
  if (!failsWith(failure, 'UNAUTHENTICATED'))
    return errorText(failure, t);

  claimError(failure);

  return t('dashboard.settings.apiDevices.pairing.approve.wrongCode');
}

// The button that had the focus is gone after a step, so the focus moves on with the person.
async function focusOn(selector: string): Promise<void> {
  await nextTick();
  form.value?.querySelector<HTMLElement>(selector)?.focus();
}

function backToCode(): void {
  device.value = undefined;
  clear();
  approved.value = false;
}

// Another device starts with the first picks again; a second look at the same one keeps what was picked.
function startOver(): void {
  backToCode();
  reset();
}

async function lookUp(): Promise<void> {
  const asked = code.value;

  backToCode();

  try {
    const found = await look.mutateAsync(asked);

    if (asked === code.value) {
      device.value = found;
    }
  } catch (failure) {
    const reason = reasonOf(failure as Error);

    if (asked === code.value) {
      error.value = reason;
    }
  }
}

async function lookAgain(): Promise<void> {
  await lookUp();

  if (device.value !== undefined) {
    error.value = t('dashboard.settings.apiDevices.pairing.approve.changed');
  }
}

async function approveShown(shown: PendingDevice): Promise<void> {
  const allowedSteps = startsSteps.value
    ? picks.value
    : null;

  clear();

  try {
    await approve.mutateAsync({
      userCode: code.value,
      shownScopes: shown.scopes,
      allowedSteps,
    });

    startOver();
    userCode.value = '';
    approved.value = true;
  } catch (failure) {
    if (failsWith(failure as Error, 'PREVIEW_STALE')) {
      claimError(failure);
      await lookAgain();

      return;
    }

    show(failure as Error, allowedSteps, reasonOf(failure as Error));

    if (failsWith(failure as Error, 'UNAUTHENTICATED')) {
      device.value = undefined;
    }
  }
}

async function submit(): Promise<void> {
  if (code.value === '' || look.isPending.value || approve.isPending.value) return;

  if (device.value === undefined) {
    await lookUp();
  } else {
    await approveShown(device.value);
  }

  await focusOn(device.value === undefined
    ? '[data-field=user-code]'
    : '[data-device]');
}

async function cancel(): Promise<void> {
  startOver();
  userCode.value = '';
  await focusOn('[data-field=user-code]');
}

if (code.value !== '') {
  void lookUp();
}
</script>

<template>
  <form ref="form" class="grid content-start gap-2" @submit.prevent="submit">
    <h3 class="text-sm font-semibold">{{ $t('dashboard.settings.apiDevices.pairing.approve.title') }}</h3>
    <Input
      v-model="userCode"
      data-field="user-code"
      maxlength="16"
      autocomplete="off"
      :disabled="approve.isPending.value"
      :aria-label="$t('dashboard.settings.apiDevices.pairing.approve.placeholder')"
      :placeholder="$t('dashboard.settings.apiDevices.pairing.approve.placeholder')"
      @update:model-value="startOver"
    />
    <InlineNotice v-if="error" data-approve-error tone="error" compact>{{ error }}</InlineNotice>
    <div v-if="device" data-device tabindex="-1" class="grid gap-3 pt-1 text-sm outline-none">
      <p class="m-0 wrap-anywhere">
        {{ $t('dashboard.settings.apiDevices.pairing.approve.device', { name: deviceName }) }}
      </p>
      <div class="grid gap-1">
        <p class="m-0 font-medium">{{ $t('dashboard.settings.apiDevices.pairing.approve.asks') }}</p>
        <ul class="m-0 grid list-disc gap-1 pl-5">
          <li v-for="scope in device.scopes" :key="scope" data-device-action>
            {{ $t(`dashboard.settings.apiDevices.scopes.${scope}`) }}
          </li>
        </ul>
      </div>
      <p v-if="device.scopes.includes('chat')" data-device-chat class="m-0 flex items-start gap-2 font-medium">
        <AlertTriangle class="mt-0.5 size-4 flex-none" aria-hidden="true" />
        {{ $t('dashboard.settings.apiDevices.pairing.approve.chat') }}
      </p>
      <NewKeySteps v-if="startsSteps" v-model="picks" :error="stepsError" />
      <p data-device-expires class="m-0 text-muted-foreground">
        {{ $t('dashboard.settings.apiDevices.pairing.approve.expires', { time: time.timeSeconds(device.expiresAt) }) }}
      </p>
      <div class="flex flex-wrap gap-2">
        <Button
          data-approve
          type="submit"
          :loading="approve.isPending.value"
          :disabled-reason="startsSteps ? waitReason : undefined"
        >
          {{ $t('dashboard.settings.apiDevices.pairing.approve.action') }}
        </Button>
        <Button
          data-cancel
          type="button"
          variant="outline"
          :disabled="approve.isPending.value"
          @click="cancel"
        >
          {{ $t('dashboard.settings.apiDevices.pairing.approve.cancel') }}
        </Button>
      </div>
    </div>
    <Button
      v-else
      data-look
      type="submit"
      variant="outline"
      :loading="look.isPending.value"
      :disabled-reason="code === '' ? $t('common.off.fillIn') : undefined"
    >
      {{ $t('dashboard.settings.apiDevices.pairing.approve.look') }}
    </Button>
    <p v-if="approved" data-approved role="status" class="m-0 text-sm text-muted-foreground">
      {{ $t('dashboard.settings.apiDevices.pairing.approve.done') }}
    </p>
  </form>
</template>
