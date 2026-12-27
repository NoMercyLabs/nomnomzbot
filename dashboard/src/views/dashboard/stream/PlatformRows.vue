<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Where the stream info goes: Twitch shows its state, Kick and YouTube connect from here, X Live is not built yet.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { useConnections, type IntegrationStatus } from '@/api/home';
import { useDisconnectPlatform } from '@/api/integrations';
import { useConnectIntegration } from '@/api/stream';
import { platformScopeSets } from '@/api/vocabulary';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ConnectionRow from '@/components/layout/ConnectionRow.vue';
import { connectionReasonKey, connectionState } from '@/components/layout/connectionState';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ProviderMark from '@/components/layout/ProviderMark.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useConnectWindow } from '@/composables/useConnectWindow';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';

const CONNECTABLE: readonly { provider: string; scopeSetKey: string }[] = Object.entries(
  platformScopeSets,
).map(([provider, scopeSetKey]) => ({ provider, scopeSetKey }));

const { t } = useI18n();
const { channelId, current } = useCurrentChannel();
const connectionsQuery = useConnections(channelId);
const { can } = useCan();
const connect = useConnectIntegration(channelId);
const connectWindow = useConnectWindow(channelId);
const state = usePanelState(connectionsQuery);

function connectionOf(provider: string): IntegrationStatus | undefined {
  return (connectionsQuery.data.value ?? []).find(
    (connection) => connection.provider === provider,
  );
}

function platformName(provider: string): string {
  return t(`common.provider.${provider}`);
}

const twitchAccount = computed(() => current.value?.displayName);

function isDead(provider: string): boolean {
  return connectionState(connectionOf(provider)) === 'attention';
}

function reasonOf(provider: string): string | undefined {
  const reasonKey = connectionReasonKey(connectionOf(provider));

  return reasonKey && t(reasonKey);
}

async function open(provider: string, scopeSetKey: string): Promise<void> {
  const url: string = await connect.mutateAsync({ provider, scopeSetKey });

  connectWindow(url);
}

// Kick is the platform that can be taken off here.
function canDisconnect(provider: string): boolean {
  return provider === 'kick' && can('integration:write');
}

// The Disconnect button says the platform is connected, so its row stays one line: a dot by the name.
function dotByName(provider: string): boolean {
  const connection = connectionOf(provider);

  return canDisconnect(provider) &&
    Boolean(connection?.connected) &&
    Boolean(connection?.accountName);
}

const disconnect = useDisconnectPlatform(channelId);
const disconnectAsked = ref(false);

const disconnectStops = computed<string[]>(() =>
  ['chat', 'commands', 'events', 'streamInfo'].map((part) =>
    t(`dashboard.stream.platforms.disconnectStops.${part}`, { platform: platformName('kick') }),
  ),
);

function disconnectKick(): void {
  disconnect.mutate('kick', {
    onSuccess: () => {
      disconnectAsked.value = false;
    },
  });
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.stream.platforms.title')"
    :description="t('dashboard.stream.platforms.description')"
    tier="quiet"
    :state="state"
    :error-text="t('dashboard.stream.platforms.error')"
    @retry="connectionsQuery.refetch()"
  >
    <RowGroup>
      <ConnectionRow
        data-platform="twitch"
        provider="twitch"
        :name="platformName('twitch')"
        :state="connectionState(connectionOf('twitch'))"
        :label="reasonOf('twitch')"
        :detail="twitchAccount"
      />
      <div v-for="target in CONNECTABLE" :key="target.provider" :data-platform="target.provider">
        <SummaryRow
          :title="platformName(target.provider)"
          :detail="connectionOf(target.provider)?.accountName ?? undefined"
          :small-end="dotByName(target.provider)"
        >
          <template #leading>
            <ProviderMark :provider="target.provider" />
          </template>
          <template v-if="dotByName(target.provider)" #detail-lead>
            <StatusBadge tone="ok" :label="t('dashboard.stream.platforms.connected')" dot-only />
          </template>
          <template #trailing>
            <div v-if="connectionOf(target.provider)?.connected" class="flex items-center gap-3">
              <StatusBadge
                v-if="!dotByName(target.provider)"
                tone="ok"
                :label="t('dashboard.stream.platforms.connected')"
              />
              <Button
                v-if="canDisconnect(target.provider)"
                type="button"
                variant="outline"
                size="sm"
                data-disconnect="kick"
                :aria-label="
                  t('dashboard.stream.platforms.disconnectLabel', {
                    platform: platformName(target.provider),
                  })
                "
                @click="disconnectAsked = true"
              >
                {{ t('dashboard.stream.platforms.disconnect') }}
              </Button>
            </div>
            <div v-else class="flex items-center gap-3">
              <StatusBadge
                :tone="isDead(target.provider) ? 'attention' : 'off'"
                :label="reasonOf(target.provider) ?? t('dashboard.stream.platforms.notConnected')"
              />
              <InlineFlow
                v-if="can('integration:write')"
                kind="confirm"
                right
                :label="
                  t('dashboard.stream.platforms.connectLabel', {
                    platform: platformName(target.provider),
                  })
                "
                :ask="
                  t('dashboard.stream.platforms.connectAsk', {
                    platform: platformName(target.provider),
                  })
                "
                :yes="t('dashboard.stream.platforms.connect')"
                :action="() => open(target.provider, target.scopeSetKey)"
              >
                <Button variant="outline" size="sm">{{
                  isDead(target.provider)
                    ? t('common.connection.reconnect')
                    : t('dashboard.stream.platforms.connect')
                }}</Button>
              </InlineFlow>
            </div>
          </template>
        </SummaryRow>
      </div>
      <SummaryRow
        :title="t('dashboard.stream.platforms.xlive')"
        data-platform="xlive"
      >
        <template #leading>
          <ProviderMark provider="x" />
        </template>
        <template #trailing>
          <StatusBadge tone="off" :label="t('dashboard.stream.platforms.unavailable')" />
        </template>
      </SummaryRow>
    </RowGroup>
    <ConfirmDialog
      v-model:open="disconnectAsked"
      :title="
        t('dashboard.stream.platforms.disconnectTitle', { platform: platformName('kick') })
      "
      :consequences="disconnectStops"
      :action="t('dashboard.stream.platforms.disconnect')"
      :pending="disconnect.isPending.value"
      @confirm="disconnectKick"
    />
  </PanelCard>
</template>
