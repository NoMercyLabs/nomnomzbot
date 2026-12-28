<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The outside services of the channel. Every row offers the same actions: Connect while it is off, Reconnect and
// Disconnect while it is in use. A service connects through its own sign-in page. Disconnecting first shows what
// stops working, with the real counts the bot reads right then. One streaming platform always stays connected.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { useConnections, type IntegrationStatus } from '@/api/home';
import {
  connectScopeSets,
  extraScopeSets,
  reconnectScopeSet,
  useConnectProvider,
  useDisconnectBlastRadius,
  useDisconnectIntegration,
  useDisconnectPlatform,
  useIntegrations,
  useRevokeAllIntegrations,
  useSpotifyCredentials,
  type ChannelIntegration,
} from '@/api/integrations';
import { streamPlatforms } from '@/api/vocabulary';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ConnectionRow, { type ConnectionState } from '@/components/layout/ConnectionRow.vue';
import { connectionReasonKey, connectionState, isInUse } from '@/components/layout/connectionState';
import ProviderMark from '@/components/layout/ProviderMark.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import RowGroup from '@/components/layout/RowGroup.vue';
import TwitchRegrantDialog from '@/components/layout/TwitchRegrantDialog.vue';
import { RouterLink } from 'vue-router';

import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useConnectWindow } from '@/composables/useConnectWindow';
import { useListSortControl } from '@/composables/useListSort';
import ListSort from '@/components/layout/ListSort.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText } from '@/lib/errors';
import { humanize } from '@/lib/text';
import ObsLinkFacts from '@/views/dashboard/obs/components/ObsLinkFacts.vue';
import { useObsLink } from '@/views/dashboard/obs/useObsLink';

import { blastLines } from '../../scripts/components/blastLines';
import SettingsPageFrame from '../components/SettingsPageFrame.vue';
import AccessLeftNotice from './components/AccessLeftNotice.vue';
import ConnectDetailsDialog from './components/ConnectDetailsDialog.vue';
import MissingTwitchScopesNotice from './components/MissingTwitchScopesNotice.vue';

const { t, te } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const integrations = useIntegrations(channelId);
const statuses = useConnections(channelId);
const connect = useConnectProvider(channelId);
const connectWindow = useConnectWindow(channelId);
const impact = useDisconnectBlastRadius(channelId);
const disconnect = useDisconnectIntegration(channelId);
const disconnectPlatform = useDisconnectPlatform(channelId);
const revokeAll = useRevokeAllIntegrations(channelId);

const spotifyApp = useSpotifyCredentials(channelId);

const error = ref<string | undefined>(undefined);
const leaving = ref<ChannelIntegration | null>(null);
const revokingAll = ref(false);
const consequences = ref<string[]>([]);

// The service that needs a detail (an app, a shop name) before its sign-in page opens.
const asking = ref<ChannelIntegration | null>(null);
const askingOpen = ref(false);
const twitchOpen = ref(false);

const rows = computed(() => integrations.data.value ?? []);

// A linked OBS tells the same two facts here as on its own page.
const obsChannelId = computed<string | null>(() =>
  rows.value.some((row) => row.id === 'obs' && isInUse(row))
    ? channelId.value
    : null,
);
const {
  summary: obsSummary,
  pending: obsPending,
  link: obsLink,
  bridgeFact: obsBridge,
  bridgeCount: obsBridgeCount,
  staleSince: obsStaleSince,
} = useObsLink(obsChannelId);

function showsObsFacts(row: ChannelIntegration): boolean {
  return row.id === 'obs' && isInUse(row) && !obsPending.value && Boolean(obsSummary.value);
}

function stateOf(row: ChannelIntegration): ConnectionState {
  if (showsObsFacts(row) && (obsLink.value.dot === 'warn' || obsLink.value.dot === 'bad'))
    return 'attention';

  return connectionState(row);
}

function offersLine(row: ChannelIntegration): string {
  return can('integration:write')
    ? offersOf(row)
    : '';
}

function keepsLastPlatform(row: ChannelIntegration): boolean {
  return can('integration:write') && isLastPlatform(row);
}

function hasDetail(row: ChannelIntegration): boolean {
  return showsObsFacts(row) || offersLine(row) !== '' || keepsLastPlatform(row);
}

const twitchInUse = computed(() => rows.value.some((row) => row.id === 'twitch' && isInUse(row)));

// In use first, then the ones to add; inside a group the chosen sort applies.
type IntegrationSort = 'name' | 'category';

const sort = useListSortControl<IntegrationSort>('settings-integrations', () => [
  { value: 'name', label: t('listSort.keys.name') },
  { value: 'category', label: t('dashboard.settings.integrations.sort.category') },
]);

const sortedRows = computed<ChannelIntegration[]>(() =>
  sort.sorted(rows.value, (row, key) => {
    switch (key) {
      case 'category':
        return `${row.category} ${row.name}`;
      case 'name':
        return row.name;
    }
  }));

const groups = computed(() => ([
  { id: 'inUse', rows: sortedRows.value.filter((row) => isInUse(row)) },
  { id: 'available', rows: sortedRows.value.filter((row) => !isInUse(row)) },
] as const).filter((group) => group.rows.length > 0));

const state = computed<PanelState>(() => {
  if (integrations.isError.value)
    return 'error';

  if (integrations.isPending.value)
    return 'loading';

  return rows.value.length === 0
    ? 'empty'
    : 'ready';
});

function statusOf(row: ChannelIntegration): IntegrationStatus | undefined {
  return (statuses.data.value ?? []).find((item) => item.provider === row.id);
}

// The exact reason a service is not plain Connected or Not connected; the row words the plain states itself.
function reasonOf(row: ChannelIntegration): string | undefined {
  if (row.decryptFailed)
    return t('dashboard.settings.integrations.decryptFailed');

  const reasonKey = connectionReasonKey(row);

  return reasonKey && t(reasonKey);
}

function accountOf(row: ChannelIntegration): string | undefined {
  return row.connectedAs ?? statusOf(row)?.accountName ?? undefined;
}

// A key the server sends shows by its translated name; an unknown key falls back to plain words, never the raw key.
function plainName(key: string): string {
  const path = `dashboard.settings.integrations.scopeSetNames.${key.replaceAll('.', '_')}`;

  return te(path)
    ? t(path)
    : humanize(key.split('.').at(-1) ?? key);
}

// The permissions Reconnect adds to a connected service, such as the YouTube member list and the analytics.
function offersOf(row: ChannelIntegration): string {
  const status = statusOf(row);

  if (!isInUse(row) || !status)
    return '';

  return (extraScopeSets[row.id] ?? [])
    .filter((set) => !status.grantedScopeSets.includes(set))
    .map(plainName)
    .join(', ');
}

const livePlatforms = computed(() =>
  streamPlatforms.filter((id) => rows.value.some((row) => row.id === id && row.connected)));

// The server keeps a platform until another one works, also when its own sign-in is dead.
function isLastPlatform(row: ChannelIntegration): boolean {
  return isInUse(row) &&
    streamPlatforms.some((id) => id === row.id) &&
    livePlatforms.value.every((id) => id === row.id);
}

// These connect from their own page, so their one action opens that page. The own bot has to: its sign-in
// starts with a request that needs the session header, which a popup on the row's API address can not send
// (it ended in "HTTP ERROR 401"). Someone who may not connect the bot gets no button.
const ownPages = {
  obs: { route: 'dashboard-obs', allowed: () => can('obs:config:write') },
  custom_bot: {
    route: 'dashboard-settings-white-label-bot',
    allowed: () => can('channelbot:connect') && can('integration:write'),
  },
} as const satisfies Record<string, { route: string; allowed: () => boolean }>;

function hasOwnPage(id: string): id is keyof typeof ownPages {
  return id in ownPages;
}

function ownPageOf(row: ChannelIntegration): string | undefined {
  if (!hasOwnPage(row.id))
    return undefined;

  const page = ownPages[row.id];

  return page.allowed()
    ? page.route
    : undefined;
}

function canConnect(row: ChannelIntegration): boolean {
  if (hasOwnPage(row.id))
    return false;

  return row.id === 'twitch'
    ? can('twitch:diagnostics:read')
    : row.id in connectScopeSets || Boolean(row.oauthUrl);
}

function hasActions(row: ChannelIntegration): boolean {
  return ownPageOf(row) !== undefined || can('integration:write');
}

// A service in use says whose account it is; one you can add says what it does.
function lineOf(row: ChannelIntegration): string {
  return (isInUse(row)
    ? accountOf(row)
    : undefined) ?? row.description;
}

function connectLabel(row: ChannelIntegration): string {
  if (!isInUse(row))
    return t('dashboard.settings.integrations.connect');

  return hasOwnPage(row.id)
    ? t('dashboard.settings.integrations.manage')
    : t('common.connection.reconnect');
}

// OBS is unlinked on its own page; the disconnect request does not know it.
function canDisconnect(row: ChannelIntegration): boolean {
  return isInUse(row) && row.id !== 'obs' && can('integration:write');
}

// A self-hosted bot can have a Spotify app for every channel; then there is nothing to fill in.
function needsDetails(row: ChannelIntegration): boolean {
  if (row.id === 'spotify')
    return !spotifyApp.data.value?.hasSharedApp || Boolean(spotifyApp.data.value.clientId);

  return row.id === 'shopify';
}

function start(row: ChannelIntegration): void {
  if (row.id === 'twitch') {
    twitchOpen.value = true;
  } else if (needsDetails(row)) {
    asking.value = row;
    askingOpen.value = true;
  } else {
    void open(row);
  }
}

async function refresh(): Promise<void> {
  await Promise.all([integrations.refetch(), statuses.refetch()]);
}

async function open(row: ChannelIntegration, shopDomain?: string): Promise<void> {
  error.value = undefined;

  try {
    const url = row.id in connectScopeSets
      ? await connect.mutateAsync({
          provider: row.id,
          scopeSetKey: isInUse(row)
            ? reconnectScopeSet(row.id)
            : undefined,
          shopDomain,
        })
      : (row.oauthUrl as string);

    connectWindow(url);
  } catch (failure) {
    error.value = errorText(failure, t);
  }
}

// Some services also end things the counts do not cover; their question says which.
function leaveDescription(): string {
  switch (leaving.value?.id) {
    case 'twitch':
      return t('dashboard.settings.integrations.confirm.twitch');
    case 'youtube':
      return t('dashboard.settings.integrations.confirm.youtube');
    default:
      return t('dashboard.settings.integrations.confirm.description');
  }
}

async function askToLeave(row: ChannelIntegration): Promise<void> {
  error.value = undefined;

  try {
    const radius = await impact.mutateAsync(row.id);

    consequences.value = blastLines(radius, t, te);
    leaving.value = row;
  } catch (failure) {
    error.value = errorText(failure, t);
  }
}

async function confirmLeave(): Promise<void> {
  const row = leaving.value;

  if (row === null) return;

  // Only the platform route also takes the bot's webhooks off Kick.
  const request = ['kick', 'kick_bot'].includes(row.id)
    ? disconnectPlatform
    : disconnect;

  try {
    await request.mutateAsync(row.id);
    toast.success(t('dashboard.settings.integrations.disconnected', { name: row.name }));
    leaving.value = null;
  } catch (failure) {
    leaving.value = null;
    error.value = errorText(failure, t);
  }
}

function setLeavingOpen(open: boolean): void {
  if (!open) {
    leaving.value = null;
  }
}

const everythingThatEnds = computed(() => ([
  'services',
  'ownBot',
  'streamApps',
  'supporters',
  'webhooks',
  'apiKeys',
  'storedKeys',
] as const).map((part) => t(`dashboard.settings.integrations.revokeAll.ends.${part}`)));

// What is still left to do by hand after the last take-back; null while there is nothing to do.
const accessLeft = computed(() => {
  const left = revokeAll.data.value;

  return left && Object.values(left).some((ids) => ids.length > 0)
    ? left
    : null;
});

// A refusal keeps the dialog open: it shows the reason, and the red button tries again.
async function confirmRevokeAll(): Promise<void> {
  try {
    await revokeAll.mutateAsync();
  } catch {
    return;
  }

  revokingAll.value = false;

  if (accessLeft.value === null) {
    toast.success(t('dashboard.settings.integrations.revokeAll.done'));
  }
}
</script>

<template>
  <SettingsPageFrame>
    <MissingTwitchScopesNotice />
    <PanelCard
      data-view="integrations"
      pad
      :title="$t('dashboard.settings.integrations.title')"
      :description="$t('dashboard.settings.integrations.description')"
      :state="state"
      :error-text="$t('dashboard.settings.integrations.loadFailed')"
      :empty-text="$t('dashboard.settings.integrations.empty')"
      :error="integrations.error.value"
      @retry="integrations.refetch()"
    >
      <div class="flex flex-col gap-4">
        <div class="flex justify-end">
          <ListSort v-bind="sort.control.value" :row-count="sortedRows.length" />
        </div>
        <section
          v-for="group in groups"
          :key="group.id"
          class="flex flex-col gap-2"
          :data-integration-group="group.id"
        >
          <h3 class="text-sm font-medium text-muted-foreground">
            {{ $t(`dashboard.settings.integrations.groups.${group.id}`) }}
          </h3>
          <RowGroup>
            <ConnectionRow
              v-for="row in group.rows"
              :key="row.id"
              :data-integration="row.id"
              :provider="row.id"
              :name="row.name"
              :state="stateOf(row)"
              :label="reasonOf(row)"
              :detail="lineOf(row)"
            >
              <template #leading>
                <ProviderMark :provider="row.id" />
              </template>
              <template v-if="hasDetail(row)" #detail>
                <div
                  v-if="showsObsFacts(row)"
                  data-slot="obs-facts"
                  class="flex flex-wrap gap-x-5 gap-y-1"
                >
                  <ObsLinkFacts
                    :link="obsLink"
                    :bridge="obsBridge"
                    :bridge-count="obsBridgeCount"
                    :stale-since="obsStaleSince"
                  />
                </div>
                <p v-if="offersLine(row)" data-slot="offers" class="m-0 text-sm text-muted-foreground">
                  {{ $t('dashboard.settings.integrations.offers', { list: offersLine(row) }) }}
                </p>
                <p v-if="keepsLastPlatform(row)" data-slot="last-platform" class="m-0 text-sm text-muted-foreground">
                  {{ $t('dashboard.settings.integrations.lastPlatform') }}
                </p>
              </template>
              <template v-if="hasActions(row)" #actions>
                <Button
                  v-if="ownPageOf(row)"
                  as-child
                  variant="outline"
                  size="sm"
                  data-action="connect"
                >
                  <RouterLink :to="{ name: ownPageOf(row) }">{{ connectLabel(row) }}</RouterLink>
                </Button>
                <Button
                  v-else-if="canConnect(row)"
                  variant="outline"
                  size="sm"
                  data-action="connect"
                  :loading="connect.isPending.value && connect.variables.value?.provider === row.id"
                  :disabled="connect.isPending.value"
                  @click="start(row)"
                >
                  {{ connectLabel(row) }}
                </Button>
                <!-- Disconnect shows its danger only on hover and keyboard focus. -->
                <Button
                  v-if="canDisconnect(row)"
                  variant="outline"
                  size="sm"
                  class="hover:text-destructive focus-visible:text-destructive"
                  data-action="disconnect"
                  :loading="impact.isPending.value && impact.variables.value === row.id"
                  :disabled="impact.isPending.value"
                  :disabled-reason="isLastPlatform(row) ? $t('common.off.lastPlatform') : undefined"
                  @click="askToLeave(row)"
                >
                  {{ $t('dashboard.settings.integrations.disconnect') }}
                </Button>
              </template>
            </ConnectionRow>
          </RowGroup>
        </section>
        <section
          v-if="can('integration:revoke-all')"
          class="flex flex-wrap items-center justify-between gap-3 border-t pt-4"
          data-slot="revoke-all"
        >
          <p class="m-0 max-w-prose text-sm text-muted-foreground">
            {{ $t('dashboard.settings.integrations.revokeAll.hint') }}
          </p>
          <Button
            variant="outline"
            size="sm"
            class="text-destructive hover:text-destructive"
            data-action="revoke-all"
            @click="revokingAll = true"
          >
            {{ $t('dashboard.settings.integrations.revokeAll.action') }}
          </Button>
        </section>
      </div>
      <InlineNotice v-if="error" tone="error" compact class="pt-3">{{ error }}</InlineNotice>
    </PanelCard>
    <AccessLeftNotice v-if="accessLeft" :left="accessLeft" />

    <TwitchRegrantDialog
      v-model:open="twitchOpen"
      :connect="twitchInUse ? 'again' : 'first'"
      @approved="refresh"
    />
    <ConnectDetailsDialog
      v-if="asking"
      v-model:open="askingOpen"
      :provider="asking.id"
      :name="asking.name"
      :reconnect="isInUse(asking)"
      @ready="open(asking, $event)"
    />
    <ConfirmDialog
      :open="leaving !== null"
      :title="$t('dashboard.settings.integrations.confirm.title', { name: leaving?.name ?? '' })"
      :description="leaveDescription()"
      :consequences="consequences"
      :action="$t('dashboard.settings.integrations.disconnect')"
      :pending="disconnect.isPending.value || disconnectPlatform.isPending.value"
      @update:open="setLeavingOpen"
      @confirm="confirmLeave"
    />
    <ConfirmDialog
      v-model:open="revokingAll"
      :title="$t('dashboard.settings.integrations.revokeAll.title')"
      :description="$t('dashboard.settings.integrations.revokeAll.description')"
      :consequences="everythingThatEnds"
      :action="$t('dashboard.settings.integrations.revokeAll.action')"
      :pending="revokeAll.isPending.value"
      @confirm="confirmRevokeAll"
    />
  </SettingsPageFrame>
</template>
