<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Two groups as in the mockup: the streaming platforms, then the bot account and the services.
// Kick and YouTube connect from here (the same flow the Stream page uses). Every other row that is off, and every
// saved sign-in that stopped working, links to the Integrations page.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBotStatus, useConnections, useHomeStats, type IntegrationStatus } from '@/api/home';
import { useConnectIntegration } from '@/api/stream';
import { platformScopeSets, streamPlatforms } from '@/api/vocabulary';
import ConnectionRow, { type ConnectionState } from '@/components/layout/ConnectionRow.vue';
import { connectionReasonKey, connectionState } from '@/components/layout/connectionState';
import InlineFlow from '@/components/layout/InlineFlow.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import type { StatusTone } from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan, useChannelIdWhen } from '@/composables/useCan';
import { useConnectWindow } from '@/composables/useConnectWindow';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { useProviderName } from '@/composables/useProviderName';

import ConnectionLink from './ConnectionLink.vue';

const dotClass = {
  ok: 'bg-success',
  bad: 'bg-destructive',
  live: 'bg-destructive',
  off: 'bg-muted-foreground',
  attention: 'bg-warning',
} as const satisfies Record<StatusTone, string>;

const { t, n } = useI18n();
const { channelId, current } = useCurrentChannel();
const { can } = useCan();
const platformName = useProviderName();

const connectionsQuery = useConnections(channelId);
const botQuery = useBotStatus(useChannelIdWhen('channelbot:read'));
const statsQuery = useHomeStats(channelId);
const connect = useConnectIntegration(channelId);
const connectWindow = useConnectWindow(channelId);
const connectionsState = usePanelState(connectionsQuery);

// The shared platform bot being in chat is not the channel's own bot account, so the row says which one it is.
const botLabel = computed(() => {
  const bot = botQuery.data.value;

  if (bot?.connected !== true)
    return t('dashboard.home.connections.botOffline');

  return bot.usesSharedBot === true
    ? t('dashboard.home.connections.botShared')
    : t('dashboard.home.connections.connected');
});

const allConnections = computed(() => connectionsQuery.data.value ?? []);
const livePlatforms = computed(() => statsQuery.data.value?.platformsLive ?? []);
const services = computed(() =>
  allConnections.value.filter(
    (connection) => !(streamPlatforms as readonly string[]).includes(connection.provider),
  ),
);

function connectionOf(provider: string): IntegrationStatus | undefined {
  return allConnections.value.find((connection) => connection.provider === provider);
}

function stateOf(provider: string): ConnectionState {
  return connectionState(connectionOf(provider));
}

function isConnected(provider: string): boolean {
  return stateOf(provider) === 'connected';
}

function isLiveOn(provider: string): boolean {
  return isConnected(provider) && livePlatforms.value.includes(provider);
}

function platformTone(provider: string): StatusTone {
  if (stateOf(provider) === 'attention')
    return 'attention';

  return isLiveOn(provider)
    ? 'ok'
    : 'off';
}

function accountOf(provider: string): string {
  const named = connectionOf(provider)?.accountName;

  return named ?? current.value?.displayName ?? '';
}

function platformLine(provider: string): string {
  const reason = connectionReasonKey(connectionOf(provider));

  if (!isConnected(provider))
    return t(reason ?? 'common.connection.disconnected');

  const account = accountOf(provider);

  // Until the stream stats arrive the line names the account and claims neither live nor offline.
  if (!statsQuery.data.value)
    return account;

  const line: string = isLiveOn(provider)
    ? t('dashboard.home.connections.platformLive', { account })
    : t('dashboard.home.connections.platformOffline', { account });
  const quota = statsQuery.data.value.youTubeQuotaRemaining;

  if (provider !== 'youtube' || quota == null)
    return line;

  return `${line} · ${t('dashboard.home.connections.quotaLeft', { count: n(Number(quota)) })}`;
}

function scopeSetOf(provider: string): string | undefined {
  return (platformScopeSets as Record<string, string>)[provider];
}

async function open(provider: string): Promise<void> {
  const scopeSetKey = scopeSetOf(provider) as string;
  const url: string = await connect.mutateAsync({ provider, scopeSetKey });

  connectWindow(url);
}

function serviceLabel(connection: IntegrationStatus): string | undefined {
  const reasonKey = connectionReasonKey(connection);

  return reasonKey && t(reasonKey);
}

// A platform with its own connect flow starts it here; a dead sign-in and Twitch go to the Integrations page.
function connectsHere(provider: string): boolean {
  return stateOf(provider) === 'disconnected' && scopeSetOf(provider) !== undefined;
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.home.connections.title')"
    tier="quiet"
    :state="connectionsState"
    :error-text="t('dashboard.home.connections.error')"
    @retry="connectionsQuery.refetch()"
  >
    <div class="flex flex-col gap-4">
      <RowGroup data-connections-group="platforms">
        <div v-for="provider in streamPlatforms" :key="provider" :data-connection="provider">
          <SummaryRow truncate :title="platformName(provider)" :detail="platformLine(provider)">
            <template #leading>
              <span
                aria-hidden="true"
                class="size-2 flex-none rounded-full"
                :class="dotClass[platformTone(provider)]"
              />
            </template>
            <template
              v-if="can('integration:write') && !isConnected(provider)"
              #trailing
            >
              <InlineFlow
                v-if="connectsHere(provider)"
                kind="confirm"
                right
                :label="
                  t('dashboard.home.connections.connectLabel', { platform: platformName(provider) })
                "
                :ask="
                  t('dashboard.home.connections.connectAsk', { platform: platformName(provider) })
                "
                :yes="t('dashboard.home.connections.connect')"
                :action="() => open(provider)"
              >
                <Button variant="outline" size="sm">{{
                  t('dashboard.home.connections.connect')
                }}</Button>
              </InlineFlow>
              <ConnectionLink
                v-else
                :name="platformName(provider)"
                :again="stateOf(provider) === 'attention'"
              />
            </template>
          </SummaryRow>
        </div>
      </RowGroup>

      <div class="flex flex-col gap-2">
        <h3 class="px-1 text-sm font-medium text-muted-foreground">
          {{ t('dashboard.home.connections.services') }}
        </h3>
        <RowGroup data-connections-group="services">
          <ConnectionRow
            v-if="can('channelbot:read')"
            data-connection="bot"
            provider="custom_bot"
            :name="t('dashboard.home.connections.bot')"
            :state="botQuery.data.value?.connected ? 'connected' : 'disconnected'"
            :label="botLabel"
            :detail="botQuery.data.value?.displayName ?? undefined"
          />
          <ConnectionRow
            v-for="connection in services"
            :key="connection.provider"
            :data-connection="connection.provider"
            :provider="connection.provider"
            :name="platformName(connection.provider)"
            :state="connectionState(connection)"
            :label="serviceLabel(connection)"
            :detail="connection.accountName ?? undefined"
          >
            <template v-if="can('integration:write') && !connection.connected" #actions>
              <ConnectionLink
                :name="platformName(connection.provider)"
                :again="connection.needsReauth"
              />
            </template>
          </ConnectionRow>
        </RowGroup>
      </div>
    </div>
  </PanelCard>
</template>
