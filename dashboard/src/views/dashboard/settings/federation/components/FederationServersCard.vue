<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The other bot servers this server knows. Only a person who runs the server sees this card, and only one who may
// manage it can connect, trust, stop trusting or answer a new key. A server is trusted after two people compared
// fingerprints.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useAcceptServerKey,
  useFederationServers,
  useOwnServerFingerprint,
  useRefuseServerKey,
  useRevokeServer,
  useTrustServer,
  type FederationServer,
  type FederationServerKey,
} from '@/api/federationPeers';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { usePanelState } from '@/composables/usePanelState';
import { useQuestion } from '@/composables/useQuestion';

import ConnectServerDialog from './ConnectServerDialog.vue';
import FederationServerRow from './FederationServerRow.vue';
import JoinServerDialog from './JoinServerDialog.vue';
import KeyFingerprint from './KeyFingerprint.vue';
import { serverName } from './serverWords';

type KeyQuestion = { server: FederationServer; key: FederationServerKey };

defineProps<{ canManage: boolean }>();

const { t } = useI18n();
const servers = useFederationServers();
const ownFingerprint = useOwnServerFingerprint();
const trust = useTrustServer();
const revoke = useRevokeServer();
const accept = useAcceptServerKey();
const refuse = useRefuseServerKey();

const state = usePanelState(servers, (rows) =>
  rows.length === 0);

const notSetUp = computed(() =>
  ownFingerprint.data.value !== undefined && !ownFingerprint.data.value
    ? t('dashboard.settings.federation.servers.notSetUp')
    : undefined);

const connectOpen = ref(false);
const joinOpen = ref(false);
const { subject: trusting, asking: trustOpen, ask: askTrust } = useQuestion<FederationServer>();
const { subject: revoking, asking: revokeOpen, ask: askRevoke } = useQuestion<FederationServer>();
const { subject: accepting, asking: acceptOpen, ask: askAccept } = useQuestion<KeyQuestion>();
const { subject: refusing, asking: refuseOpen, ask: askRefuse } = useQuestion<KeyQuestion>();

const nameOf = (server: FederationServer | undefined | null) =>
  server
    ? serverName(server)
    : '';

// A known server that connects again is trusted already; a new key of it waits on its row.
function connected(server: FederationServer): void {
  if (server.trustState === 'pending') {
    askTrust(server);
  }
}

function confirmTrust(): void {
  if (trusting.value === null) return;

  trust.mutate(trusting.value.id, {
    onSuccess: () => {
      trustOpen.value = false;
    },
  });
}

function confirmRevoke(): void {
  if (revoking.value === null) return;

  revoke.mutate(revoking.value.id, {
    onSuccess: () => {
      revokeOpen.value = false;
    },
  });
}

function confirmAccept(): void {
  if (accepting.value === null) return;

  const { server, key } = accepting.value;

  accept.mutate({ peerId: server.id, keyId: key.keyId }, {
    onSuccess: () => {
      acceptOpen.value = false;
    },
  });
}

function confirmRefuse(): void {
  if (refusing.value === null) return;

  const { server, key } = refusing.value;

  refuse.mutate({ peerId: server.id, keyId: key.keyId }, {
    onSuccess: () => {
      refuseOpen.value = false;
    },
  });
}
</script>

<template>
  <PanelCard
    data-view="federation-servers"
    :title="$t('dashboard.settings.federation.servers.title')"
    :description="$t('dashboard.settings.federation.servers.description')"
    :state="state"
    :empty-title="$t('dashboard.settings.federation.servers.emptyTitle')"
    :empty-text="$t('dashboard.settings.federation.servers.emptyText')"
    :error-text="$t('dashboard.settings.federation.servers.loadFailed')"
    :error="servers.error.value"
    actions-last-on-phone
    @retry="servers.refetch()"
  >
    <template v-if="canManage" #actions>
      <Button
        variant="outline"
        data-server-join
        :disabled-reason="notSetUp"
        @click="joinOpen = true"
      >
        {{ $t('dashboard.settings.federation.servers.join.open') }}
      </Button>
      <Button data-server-connect :disabled-reason="notSetUp" @click="connectOpen = true">
        {{ $t('dashboard.settings.federation.servers.connect.open') }}
      </Button>
    </template>
    <RowGroup>
      <FederationServerRow
        v-for="server in servers.data.value"
        :key="server.id"
        :server="server"
        :can-manage="canManage"
        @trust="askTrust(server)"
        @revoke="askRevoke(server)"
        @accept="askAccept({ server, key: $event })"
        @refuse="askRefuse({ server, key: $event })"
      />
    </RowGroup>
  </PanelCard>

  <template v-if="canManage">
    <ConnectServerDialog v-model:open="connectOpen" @connected="connected" />
    <JoinServerDialog v-model:open="joinOpen" @connected="connected" />

    <ConfirmDialog
      v-model:open="trustOpen"
      tone="default"
      :title="$t('dashboard.settings.federation.servers.trust.title', { name: nameOf(trusting) })"
      :description="$t('dashboard.settings.federation.servers.trust.description')"
      :action="$t('dashboard.settings.federation.servers.trust.action')"
      :cancel="$t('dashboard.settings.federation.servers.trust.later')"
      :pending="trust.isPending.value"
      @confirm="confirmTrust"
    >
      <div class="grid gap-3">
        <KeyFingerprint
          v-for="key in trusting?.activeKeys"
          :key="key.id"
          :label="$t('dashboard.settings.federation.servers.otherFingerprint')"
          :value="key.fingerprint"
        />
        <KeyFingerprint
          :label="$t('dashboard.settings.federation.servers.ownFingerprint')"
          :value="ownFingerprint.data.value"
        />
      </div>
    </ConfirmDialog>

    <ConfirmDialog
      v-model:open="revokeOpen"
      :title="$t('dashboard.settings.federation.servers.revoke.title', { name: nameOf(revoking) })"
      :description="$t('dashboard.settings.federation.servers.revoke.effect', {
        name: nameOf(revoking),
      })"
      :action="$t('dashboard.settings.federation.servers.revoke.action')"
      :pending="revoke.isPending.value"
      @confirm="confirmRevoke"
    />

    <ConfirmDialog
      v-model:open="acceptOpen"
      tone="default"
      :title="$t('dashboard.settings.federation.servers.newKey.acceptTitle', {
        name: nameOf(accepting?.server),
      })"
      :description="$t('dashboard.settings.federation.servers.newKey.acceptEffect')"
      :action="$t('dashboard.settings.federation.servers.newKey.acceptAction')"
      :pending="accept.isPending.value"
      @confirm="confirmAccept"
    >
      <KeyFingerprint
        :label="$t('dashboard.settings.federation.servers.newKey.waiting')"
        :value="accepting?.key.fingerprint"
      />
    </ConfirmDialog>

    <ConfirmDialog
      v-model:open="refuseOpen"
      :title="$t('dashboard.settings.federation.servers.newKey.refuseTitle', {
        name: nameOf(refusing?.server),
      })"
      :description="$t('dashboard.settings.federation.servers.newKey.refuseEffect')"
      :action="$t('dashboard.settings.federation.servers.newKey.refuseAction')"
      :pending="refuse.isPending.value"
      @confirm="confirmRefuse"
    />
  </template>
</template>
