<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Federation: which data this channel shares with, or accepts from, other bot instances. Every kind is off until
// the streamer picks accept, share or both. A choice made for all trusted peers is one row per kind; a choice that
// names one peer is listed below it. The page follows the bot: a change made elsewhere shows without a reload.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  federationOptInTypes,
  useDisableFederationOptIn,
  useFederationOptIns,
  useSaveFederationOptIn,
  type FederationDirection,
  type FederationOptIn,
  type FederationOptInType,
} from '@/api/federation';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { errorText } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import FederationChoiceRow, { type FederationChoice } from './components/FederationChoiceRow.vue';
import FederationPeerRow from './components/FederationPeerRow.vue';
import FederationServersCard from './components/FederationServersCard.vue';
import MassBanOptInCard from './components/MassBanOptInCard.vue';
import NetworkBlockOptInCard from './components/NetworkBlockOptInCard.vue';
import SharedRestrictionsCard from './components/SharedRestrictionsCard.vue';

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const { can: canOnPlatform } = usePlatformCan();
const optIns = useFederationOptIns(channelId);
const save = useSaveFederationOptIn(channelId);
const disable = useDisableFederationOptIn(channelId);

const state = usePanelState(optIns);

const pageError = ref<string | undefined>(undefined);
const busy = ref(false);

const rows = computed(() => optIns.data.value ?? []);

const anyPeerRows = computed(() => rows.value.filter((optIn) => !optIn.peerId));

const peerRows = computed(() => rows.value.filter((optIn) => optIn.peerId && optIn.isEnabled));

function rowOf(type: FederationOptInType): FederationOptIn | undefined {
  return anyPeerRows.value.find((optIn) => optIn.optInType === type);
}

function choiceOf(type: FederationOptInType): FederationChoice {
  const row = rowOf(type);

  return row?.isEnabled
    ? (row.direction as FederationDirection)
    : 'off';
}

async function run(action: () => Promise<void>): Promise<void> {
  if (busy.value) return;

  pageError.value = undefined;
  busy.value = true;

  try {
    await action();
  } catch (failure) {
    pageError.value = errorText(failure, t);
  } finally {
    busy.value = false;
  }
}

// Off keeps the saved way and turns the choice off; a way turns the choice on for any trusted peer.
async function choose(type: FederationOptInType, choice: FederationChoice): Promise<void> {
  const row = rowOf(type);

  if (choice === 'off') {
    if (row === undefined) return;

    await run(() =>
      save.mutateAsync({
        peerId: null,
        optInType: type,
        direction: row.direction,
        isEnabled: false,
      }));

    return;
  }

  await run(() =>
    save.mutateAsync({
      peerId: null,
      optInType: type,
      direction: choice,
      isEnabled: true,
    }));
}

const turnOffOpen = ref(false);
const turningOff = ref<FederationOptIn | undefined>(undefined);
const turningOffWhat = computed(() => {
  const optIn = turningOff.value;

  return optIn === undefined
    ? ''
    : t(`dashboard.settings.federation.type.${optIn.optInType}.title`);
});

function askTurnOff(optIn: FederationOptIn): void {
  turningOff.value = optIn;
  turnOffOpen.value = true;
}

// A refused change leaves the question open with the reason on it.
function confirmTurnOff(): void {
  if (turningOff.value === undefined) return;

  disable.mutate(turningOff.value.id, {
    onSuccess: () => {
      turnOffOpen.value = false;
    },
  });
}
</script>

<template>
  <SettingsPageFrame :crumb="$t('frame.group.settings.connections')">
    <PanelCard
      data-view="federation"
      tier="lead"
      :title="$t('dashboard.settings.federation.title')"
      :description="$t('dashboard.settings.federation.description')"
      :state="state"
      :error-text="$t('dashboard.settings.federation.loadFailed')"
      :error="optIns.error.value"
      @retry="optIns.refetch()"
    >
      <RowGroup>
        <FederationChoiceRow
          v-for="type in federationOptInTypes"
          :key="type"
          :type="type"
          :choice="choiceOf(type)"
          :busy="busy || !can('federation:optin:write')"
          @choose="choose(type, $event)"
        />
      </RowGroup>
    </PanelCard>

    <PanelCard
      v-if="peerRows.length > 0"
      data-view="federation-peers"
      :title="$t('dashboard.settings.federation.peers.title')"
      :description="$t('dashboard.settings.federation.peers.description')"
    >
      <RowGroup>
        <FederationPeerRow
          v-for="optIn in peerRows"
          :key="optIn.id"
          :opt-in="optIn"
          :busy="busy"
          :can-disable="can('federation:optin:delete')"
          @disable="askTurnOff(optIn)"
        />
      </RowGroup>
    </PanelCard>
    <ConfirmDialog
      v-model:open="turnOffOpen"
      :title="$t('dashboard.settings.federation.peers.askTitle', { what: turningOffWhat })"
      :description="$t('dashboard.settings.federation.peers.askEffect', {
        what: turningOffWhat,
        peer: turningOff?.peerId ?? '',
      })"
      :action="$t('dashboard.settings.federation.peers.askAction')"
      :pending="disable.isPending.value"
      @confirm="confirmTurnOff"
    />

    <!-- The other servers are a matter of the person who runs this one; a streamer does not see them. -->
    <FederationServersCard
      v-if="canOnPlatform('audit:read')"
      :can-manage="canOnPlatform('iam:manage')"
    />

    <!-- Only the broadcaster may make these two choices, so nobody else sees them (Stoney 2026-11-18). -->
    <NetworkBlockOptInCard v-if="can('moderation:networkblock:optin')" />

    <MassBanOptInCard v-if="can('moderation:massban:optout')" />

    <SharedRestrictionsCard v-if="can('moderation:suspicioususer:read')" />

    <InlineNotice v-if="pageError" tone="error" compact class="pt-3">{{ pageError }}</InlineNotice>
  </SettingsPageFrame>
</template>
