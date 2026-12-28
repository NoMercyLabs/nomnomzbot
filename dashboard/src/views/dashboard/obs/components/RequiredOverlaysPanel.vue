<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The one place for the overlays the bot cannot work without (alerts, audio, TTS caption, raid recap).
// Each is one browser source in OBS. The first one not loaded yet gets the one primary button; the rest are outline.
// The address holds a secret token: it lives in the setup dialog's Copy button and the page never prints it.
// Each row says Connect until the overlay is loaded in OBS, then Configure; both open the setup dialog.
// The id is the anchor a setup guide links to: /app/<channel>/obs#required-overlays.
import { computed } from 'vue';

import { useObsBridge } from '@/api/obs';
import type { ObsBrowserSource, RequiredOverlay } from '@/api/widgets';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SecretOnceDialog from '@/components/layout/SecretOnceDialog.vue';
import type { PanelState } from '@/composables/usePanelState';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useObsLegacyAddressDeadline } from '@/composables/useObsLegacyAddress';
import ObsSetupAction from '@/views/dashboard/overlays/components/ObsSetupAction.vue';
import { overlayHealth } from '@/views/dashboard/overlays/components/overlayHealth';

import { sourceReasonKey } from '../obsHealth';
import { useObsBridgeAddress } from '../useObsBridgeAddress';
import ObsLegacyAddressNotice from './ObsLegacyAddressNotice.vue';

const props = defineProps<{
  overlays: readonly RequiredOverlay[] | undefined;
  panelState: PanelState;
  error?: Error | null;
}>();

defineEmits<{ retry: [] }>();

// The first surface that is switched on but not open in OBS: the one thing to do next.
const nextKey = computed<string | null>(
  () =>
    props.overlays?.find(
      (overlay: RequiredOverlay) =>
        overlay.widget.isEnabled && !overlay.widget.isAttached && !!overlay.widget.overlayUrl,
    )?.key ?? null,
);

// The OBS control bridge is a browser source too. Its address is read when Copy is pressed, never kept on the page.
// The bridge page is fixed, not a catalog widget: a 1 x 1 invisible page that must stay open to keep the
// control link alive (ObsBridgeHostController.cs), so audio and shutdown are both off.
const BRIDGE_SETUP = {
  width: 1,
  height: 1,
  controlAudioViaObs: false,
  shutdownWhenHidden: false,
} as const satisfies ObsBrowserSource;
const { channelId } = useCurrentChannel();
const { can } = useCan();
const canCopyBridge = computed<boolean>(() => can('obs:config:write'));
const bridgeChannelId = computed<string | null>(() =>
  can('obs:config:read')
    ? channelId.value
    : null,
);
const bridge = useObsBridge(bridgeChannelId);
const bridgeOpen = computed<boolean>(() => Number(bridge.data.value?.instanceCount ?? 0) > 0);
const bridgeDot = computed<string>(() =>
  bridgeOpen.value
    ? 'ok'
    : 'warn',
);
const bridgeMeta = computed<string>(() => {
  if (!canCopyBridge.value)
    return 'dashboard.obs.required.bridge.locked';

  return bridgeOpen.value
    ? 'dashboard.obs.sources.loaded'
    : 'dashboard.obs.sources.notLoaded';
});
// The bridge comes first: without it the dashboard cannot drive OBS at all, so it is set up before any overlay.
const bridgeIsNext = computed<boolean>(() => !bridgeOpen.value && canCopyBridge.value);
const overlayNextKey = computed<string | null>(() =>
  bridgeIsNext.value
    ? null
    : nextKey.value);

const {
  revealed,
  hidden,
  confirming,
  rotating,
  resolve: bridgeAddress,
  rotate,
  done,
} = useObsBridgeAddress(channelId);
const legacyDeadline = useObsLegacyAddressDeadline();
</script>

<template>
  <PanelCard
    id="required-overlays"
    data-required-overlays
    :title="$t('dashboard.obs.required.title')"
    :description="$t('dashboard.obs.required.description')"
    :state="panelState"
    :empty-text="$t('dashboard.obs.required.empty')"
    :error-text="$t('dashboard.obs.required.loadError')"
    :error="error"
    @retry="$emit('retry')"
  >
    <div class="px-1 py-0.5">
      <ObsLegacyAddressNotice v-if="legacyDeadline" :allowed-until="legacyDeadline" class="m-2">
        <template v-if="canCopyBridge" #action>
          <Button variant="outline" data-obs-rotate @click="confirming = true">
            {{ $t('dashboard.obs.required.bridge.rotate') }}
          </Button>
        </template>
      </ObsLegacyAddressNotice>
      <InlineNotice v-else-if="hidden" tone="info" class="m-2" data-obs-address-hidden>
        {{ $t('dashboard.obs.required.bridge.hidden') }}
        <template v-if="canCopyBridge" #action>
          <Button variant="outline" data-obs-rotate @click="confirming = true">
            {{ $t('dashboard.obs.required.bridge.rotate') }}
          </Button>
        </template>
      </InlineNotice>
      <SummaryRow
        data-required-bridge
        :title="$t('dashboard.obs.required.bridge.name')"
        :detail="$t('dashboard.obs.required.bridge.detail')"
        :meta="$t(bridgeMeta)"
      >
        <template #leading>
          <span data-obs-dot="required" class="dot" :class="bridgeDot" aria-hidden="true" />
        </template>
        <template #trailing>
          <ObsSetupAction
            :title="$t('dashboard.obs.required.bridge.name')"
            :setup="BRIDGE_SETUP"
            :connected="bridgeOpen"
            :primary="bridgeIsNext"
            :disabled-reason="canCopyBridge ? undefined : $t('common.readOnly')"
            :resolve-address="bridgeAddress"
          />
        </template>
      </SummaryRow>
      <SummaryRow
        v-for="overlay in overlays"
        :key="overlay.key"
        :data-required-overlay="overlay.key"
        :title="$t(`dashboard.obs.required.surfaces.${overlay.key}.name`)"
        :detail="$t(`dashboard.obs.required.surfaces.${overlay.key}.detail`)"
        :meta="$t(sourceReasonKey(overlay.widget))"
      >
        <template #leading>
          <span data-obs-dot="required" class="dot" :class="overlayHealth(overlay.widget)" aria-hidden="true" />
        </template>
        <template #trailing>
          <ObsSetupAction
            compact
            :title="$t(`dashboard.obs.required.surfaces.${overlay.key}.name`)"
            :setup="overlay.widget.obsSetup"
            :connected="overlay.widget.isAttached"
            :expected="overlay.widget.isEnabled"
            :primary="overlay.key === overlayNextKey"
            :place-key="overlay.key"
            :resolve-address="async () => overlay.widget.overlayUrl"
          />
        </template>
      </SummaryRow>
    </div>
    <ConfirmDialog
      v-model:open="confirming"
      :title="$t('dashboard.obs.required.bridge.rotateConfirm.title')"
      :description="$t('dashboard.obs.required.bridge.rotateConfirm.description')"
      :consequences="[$t('dashboard.obs.required.bridge.rotateConfirm.old')]"
      :action="$t('dashboard.obs.required.bridge.rotateConfirm.action')"
      :pending="rotating"
      @confirm="rotate"
    />
    <SecretOnceDialog
      :secret="revealed"
      :title="$t('dashboard.obs.required.bridge.revealed.title')"
      :description="$t('dashboard.obs.required.bridge.revealed.description')"
      :warning="$t('dashboard.obs.required.bridge.revealed.warning')"
      :copy-label="$t('dashboard.obs.required.bridge.revealed.copy')"
      :done-label="$t('dashboard.obs.required.bridge.revealed.done')"
      @done="done"
    />
  </PanelCard>
</template>
