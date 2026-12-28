<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Edit the saved OBS link in a dialog. The password is write only: the box starts empty, a stored one is
// kept when the box stays empty, and "Remove password" clears it on purpose.
import { computed, ref, watch } from 'vue';

import { ApiError } from '@/api/errors';
import type { ObsConnection } from '@/api/obs';
import { useObsSaveConnection } from '@/api/obsControl';
import DateTime from '@/components/layout/DateTime.vue';
import EventKindMask from '@/components/layout/EventKindMask.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import { Button } from '@/components/ui/button';
import { FieldInfo } from '@/components/ui/field';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

import DirectAddressNotice from './DirectAddressNotice.vue';
import { addressRefused } from '../obsHealth';
import { toastObsError } from '../obsToast';

const props = defineProps<{ connection: ObsConnection | null | undefined }>();

const open = defineModel<boolean>('open', { required: true });

const { channelId } = useCurrentChannel();
const save = useObsSaveConnection(channelId);

// The form shows only once the API has sent the connection (a channel with none stored reads back the
// server defaults), so these start empty and are filled from it, never from a default written here.
const mode = ref<string>('');
const host = ref<string>('');
const port = ref<string>('');
const mask = ref<number>(0);
const enabled = ref<boolean>(false);
const password = ref<string>('');
const clearPassword = ref<boolean>(false);
const address = computed<string>(() => `${host.value}:${port.value}`);
// The address the bot refused on the last save; typing another one takes the notice away.
const refusedAddress = ref<string>('');

// Each opening starts from the stored link, so a canceled edit leaves nothing behind.
watch(
  [() => props.connection, open],
  ([connection, shown]) => {
    if (!connection || !shown) return;

    mode.value = connection.mode;
    host.value = connection.host ?? '';
    port.value = String(connection.port ?? '');
    mask.value = Number(connection.eventSubscriptionsMask);
    enabled.value = connection.isEnabled;
    password.value = '';
    clearPassword.value = false;
    refusedAddress.value = '';
  },
  { immediate: true },
);

// Null keeps the stored password, an empty string clears it, text replaces it.
function passwordToSend(): string | null {
  if (password.value !== '')
    return password.value;

  return clearPassword.value
    ? ''
    : null;
}

function showRefusal(error: Error): void {
  if (error instanceof ApiError && error.serverCode === 'OBS_ADDRESS_NOT_PUBLIC') {
    refusedAddress.value = address.value;

    return;
  }

  toastObsError(error);
}

function saveAs(route: string): void {
  save.mutate({
    mode: route,
    host: host.value,
    port: Number.parseInt(port.value, 10),
    password: passwordToSend(),
    eventSubscriptionsMask: mask.value,
    isEnabled: enabled.value,
  }, {
    onSuccess: () => {
      open.value = false;
    },
    onError: showRefusal,
  });
}

function submit(): void {
  if (props.connection) {
    saveAs(mode.value);
  }
}
</script>

<template>
  <FormDialog
    v-if="connection"
    v-model:open="open"
    data-obs-connection-dialog
    :title="$t('dashboard.obs.connectionForm.title')"
    :description="$t('dashboard.obs.connectionForm.description')"
    :action="$t('dashboard.obs.connectionForm.save')"
    :pending="save.isPending.value"
    @submit="submit"
  >
    <template #header-action>
      <LabeledSwitch
        v-model="enabled"
        data-obs-enabled
        :label="$t('dashboard.obs.connectionForm.enabled')"
      />
    </template>
    <div class="flex flex-col items-start gap-2">
      <span class="text-sm font-medium" aria-hidden="true">
        {{ $t('dashboard.obs.connectionForm.route') }}
      </span>
      <SegmentedControl
        v-model="mode"
        data-obs-route
        :label="$t('dashboard.obs.connectionForm.route')"
        :options="[
          { value: 'direct', label: $t('dashboard.obs.connectionForm.routeDirect') },
          { value: 'bridge', label: $t('dashboard.obs.connectionForm.routeBridge') },
        ]"
      />
    </div>
    <div v-if="mode !== 'bridge'" class="grid grid-cols-[1fr_6rem] gap-2">
      <Field>
        <FieldLabel for="obs-host">{{ $t('dashboard.obs.connectionForm.host') }}</FieldLabel>
        <Input id="obs-host" v-model="host" data-obs-host />
      </Field>
      <Field>
        <FieldLabel for="obs-port">{{ $t('dashboard.obs.connectionForm.port') }}</FieldLabel>
        <NumberInput
          id="obs-port"
          v-model="port"
          as-text
          data-obs-port
          :min="1"
          :max="65535"
        />
      </Field>
    </div>
    <Field>
      <FieldLabel for="obs-password">{{ $t('dashboard.obs.connectionForm.password') }}</FieldLabel>
      <Input
        id="obs-password"
        v-model="password"
        data-obs-password
        type="password"
        autocomplete="new-password"
      />
      <p v-if="connection.hasPassword" data-obs-password-kept class="flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
        {{ $t('dashboard.obs.connectionForm.passwordKept') }}
        <Button
          data-obs-password-clear
          type="button"
          variant="ghost"
          size="sm"
          :aria-pressed="clearPassword"
          @click="clearPassword = !clearPassword"
        >
          {{ $t('dashboard.obs.connectionForm.passwordClear') }}
        </Button>
      </p>
    </Field>
    <fieldset class="grid gap-2">
      <legend class="flex items-center gap-1 text-sm font-medium">
        {{ $t('dashboard.obs.connectionForm.mask') }}
        <FieldInfo>{{ $t('dashboard.obs.connectionForm.maskHelp') }}</FieldInfo>
      </legend>
      <EventKindMask
        v-model="mask"
        data-obs-mask
        :kinds="connection.eventKinds"
        prefix="dashboard.obs.kinds"
      />
    </fieldset>
    <DirectAddressNotice
      v-if="refusedAddress === address"
      app="OBS"
      :address="address"
      :pending="save.isPending.value"
      may-fix
      @bridge="saveAs('bridge')"
    />
    <InlineNotice v-else-if="connection.lastError && !addressRefused(connection)" data-obs-last-error tone="error" compact>
      {{ $t('dashboard.obs.connectionForm.lastError', { error: connection.lastError }) }}
    </InlineNotice>
    <p v-if="connection.lastConnectedAt" data-obs-last-connected class="text-sm text-muted-foreground">
      {{ $t('dashboard.obs.connectionForm.lastConnected') }}
      <DateTime :value="connection.lastConnectedAt" variant="relative" />
    </p>
  </FormDialog>
</template>
