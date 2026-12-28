<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The VTube Studio link: where the bot dials and whether the one-time approval is done.
// Save is the one primary action; Authorize is outline.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { ApiError } from '@/api/errors';
import { useVtsAuthorize, useVtsSaveConnection, type VtsConnection } from '@/api/vts';
import DateTime from '@/components/layout/DateTime.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import EventKindMask from '@/components/layout/EventKindMask.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import RowGroup from '@/components/layout/RowGroup.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useObsLegacyAddressDeadline } from '@/composables/useObsLegacyAddress';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import { ensureWords } from '@/i18n';
import DirectAddressNotice from '@/views/dashboard/obs/components/DirectAddressNotice.vue';
import ObsLegacyAddressNotice from '@/views/dashboard/obs/components/ObsLegacyAddressNotice.vue';
import { obsWords } from '@/views/dashboard/obs/obsWords';

import { toastVtsError } from '../vtsToast';
import { vtsHealth, type VtsHealth } from '../vtsHealth';

// The notice about the old OBS address, and its button, use the words of the OBS page.
void ensureWords(obsWords);

const props = defineProps<{
  connection: VtsConnection | null | undefined;
  panelState: PanelState;
  error?: Error | null;
}>();

defineEmits<{ retry: [] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const save = useVtsSaveConnection(channelId);
const authorize = useVtsAuthorize(channelId);

type VtsForm = {
  mode: string;
  endpoint: string;
  eventSubscriptionsMask: number;
  isEnabled: boolean;
};

// The form shows only once the API has sent the connection (a channel with none stored reads back the
// server defaults), so it is filled from that, never from a default written here.
function formOf(connection: VtsConnection | null | undefined): VtsForm | null {
  if (!connection)
    return null;

  return {
    mode: connection.mode,
    endpoint: connection.endpoint,
    eventSubscriptionsMask: Number(connection.eventSubscriptionsMask),
    isEnabled: connection.isEnabled,
  };
}

const {
  draft,
  dirty,
  submit,
  discard,
} = useSettingsDraft<VtsForm | null>({
  saved: () => formOf(props.connection),
  writable: () => can('vts:config:write'),
  send: async (form) => {
    await save.mutateAsync(form);
    refusedNow.value = '';
  },
  refused: (error) => showRefusal(error, draft.value?.endpoint ?? ''),
});

const legacyDeadline = useObsLegacyAddressDeadline();
const health = computed<VtsHealth>(() => vtsHealth(props.connection));
const modes = computed(() => [
  { value: 'direct', label: t('dashboard.vts.connection.modes.direct') },
  { value: 'bridge', label: t('dashboard.vts.connection.modes.bridge') },
]);
// Over the bridge the OBS source keeps the key, so a link that answers is the proof of the approval.
const approval = computed<'bot' | 'bridge' | 'none'>(() => {
  if (props.connection?.mode === 'bridge')
    return props.connection.status === 'connected'
      ? 'bridge'
      : 'none';

  return props.connection?.hasPluginToken
    ? 'bot'
    : 'none';
});
const APPROVAL_TEXT = {
  bot: 'dashboard.vts.connection.tokenStored',
  bridge: 'dashboard.vts.connection.tokenInBridge',
  none: 'dashboard.vts.connection.tokenMissing',
} as const;
const tokenText = computed<string>(() => t(APPROVAL_TEXT[approval.value]));

// The address the bot refused just now, on a save (the typed one) or on Authorize (the stored one).
const refusedNow = ref<string>('');

watch([() => draft.value?.endpoint, () => draft.value?.mode], () => {
  refusedNow.value = '';
});

const refusedAddress = computed<string>(() => {
  if (refusedNow.value !== '')
    return refusedNow.value;

  return props.connection?.mode === 'direct' && health.value.reason === 'addressRefused'
    ? props.connection.endpoint
    : '';
});

function showRefusal(error: Error, address: string): void {
  if (error instanceof ApiError && error.serverCode === 'VTS_ADDRESS_NOT_PUBLIC') {
    refusedNow.value = address;
  } else {
    toastVtsError(error);
  }
}

// Only the way the bot connects changes: the address and the event kinds stay stored.
function moveToBridge(): void {
  save.mutate(
    {
      mode: 'bridge',
      endpoint: refusedAddress.value,
      eventSubscriptionsMask: draft.value?.eventSubscriptionsMask ?? 0,
      isEnabled: true,
    },
    {
      onSuccess: () => {
        refusedNow.value = '';
      },
      onError: toastVtsError,
    },
  );
}

function authorizeNow(): void {
  authorize.mutate(undefined, {
    onError: (error) => showRefusal(error, props.connection?.endpoint ?? ''),
  });
}
</script>

<template>
  <PanelCard
    pad
    :title="$t('dashboard.vts.connection.title')"
    :state="panelState"
    :error-text="$t('dashboard.vts.connection.loadError')"
    :error="error"
    @retry="$emit('retry')"
  >
    <div data-vts-connection>
      <ObsLegacyAddressNotice v-if="legacyDeadline" :allowed-until="legacyDeadline" class="mb-2">
        <template #action>
          <Button as-child variant="outline" size="sm">
            <RouterLink data-obs-legacy-open :to="{ name: 'dashboard-obs' }">
              {{ $t('dashboard.obs.required.bridge.legacy.openObs') }}
            </RouterLink>
          </Button>
        </template>
      </ObsLegacyAddressNotice>
      <DirectAddressNotice
        v-if="refusedAddress"
        class="mb-2"
        app="VTube Studio"
        :address="refusedAddress"
        :pending="save.isPending.value"
        :may-fix="can('vts:config:write')"
        @bridge="moveToBridge"
      />
      <RowGroup>
        <SummaryRow
          :title="$t('dashboard.vts.connection.link')"
          :detail="$t(`dashboard.vts.status.${health.reason}`)"
        >
          <template #detail-lead>
            <span data-vts-dot class="dot" :class="health.dot" aria-hidden="true" />
          </template>
        </SummaryRow>
        <SummaryRow
          v-if="connection?.lastConnectedAt"
          data-vts-last-connected
          :title="$t('dashboard.vts.connection.lastConnected')"
        >
          <template #detail-lead>
            <DateTime :value="connection.lastConnectedAt" variant="relative" />
          </template>
        </SummaryRow>
        <SummaryRow :title="$t('dashboard.vts.connection.token')" :detail="tokenText">
          <template #detail-lead>
            <span
              data-vts-token-dot
              class="dot"
              :class="approval === 'none' ? 'warn' : 'ok'"
              aria-hidden="true"
            />
          </template>
        </SummaryRow>
      </RowGroup>
    </div>
    <form
      v-if="connection && draft && can('vts:config:write')"
      id="vts-connection-form"
      class="grid gap-3 pt-3"
      @submit.prevent="submit"
    >
      <fieldset class="grid gap-3">
        <label class="flex items-center justify-between gap-3 text-sm font-medium">
          {{ $t("dashboard.vts.connection.enabled") }}
          <Checkbox
            v-model="draft.isEnabled"
            data-vts-enabled
            :aria-label="$t('dashboard.vts.connection.enabled')"
          />
        </label>
        <SegmentedControl
          v-model="draft.mode"
          data-vts-mode
          :label="$t('dashboard.vts.connection.mode')"
          :options="modes"
        />
        <Field class="gap-1">
          <FieldLabel for="vts-endpoint" class="font-normal text-muted-foreground">
            {{ $t("dashboard.vts.connection.endpoint") }}
          </FieldLabel>
          <Input id="vts-endpoint" v-model="draft.endpoint" data-vts-endpoint />
        </Field>
        <div class="grid gap-2 text-sm text-muted-foreground">
          {{ $t("dashboard.vts.connection.mask") }}
          <EventKindMask
            v-model="draft.eventSubscriptionsMask"
            data-vts-mask
            :kinds="connection.eventKinds"
            prefix="dashboard.vts.connection.kinds"
          />
          <span>{{ $t("dashboard.vts.connection.maskHelp") }}</span>
        </div>
      </fieldset>
      <p v-if="authorize.isPending.value" class="text-sm text-muted-foreground">
        {{ $t("dashboard.vts.connection.waitingHelp") }}
      </p>
    </form>
    <template v-if="connection && can('vts:config:write')" #footer>
      <EditorFooter
        form="vts-connection-form"
        :dirty="dirty"
        :saving="save.isPending.value"
        @discard="discard"
      >
        <template #extra>
          <Button
            data-vts-authorize
            type="button"
            variant="outline"
            size="sm"
            :loading="authorize.isPending.value"
            @click="authorizeNow"
          >
            {{
              authorize.isPending.value
                ? $t("dashboard.vts.connection.waiting")
                : $t("dashboard.vts.connection.authorize")
            }}
          </Button>
        </template>
      </EditorFooter>
    </template>
  </PanelCard>
</template>
