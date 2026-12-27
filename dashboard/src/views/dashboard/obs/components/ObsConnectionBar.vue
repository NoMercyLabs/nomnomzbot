<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The OBS link on one line at the top of the page: the saved connection and the browser-source bridge,
// each a dot (green works, orange needs a look, red failed, gray off) with the reason, and Edit connection.
import { computed, ref } from 'vue';

import type { ObsBridgeStatus, ObsConnection } from '@/api/obs';
import { useObsSaveConnection } from '@/api/obsControl';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import type { PanelState } from '@/composables/usePanelState';
import Settings from '~icons/nnz/settings';

import DirectAddressNotice from './DirectAddressNotice.vue';
import ObsConnectionForm from './ObsConnectionForm.vue';
import ObsLinkFacts from './ObsLinkFacts.vue';
import ObsSetupGuide from './ObsSetupGuide.vue';
import { addressRefused, bridgeHealth, connectionHealth, type Health } from '../obsHealth';
import { toastObsError } from '../obsToast';

const props = withDefaults(
  defineProps<{
    connection: ObsConnection | null | undefined;
    bridge: ObsBridgeStatus | null | undefined;
    unreachable: boolean;
    panelState: PanelState;
    staleSince?: number | null;
  }>(),
  { staleSince: null },
);

defineEmits<{ retry: [] }>();

const { can } = useCan();

const editing = ref<boolean>(false);

const link = computed<Health>(() => connectionHealth(props.connection, props.unreachable));
const bridgeRow = computed<Health>(() => bridgeHealth(props.connection, props.bridge));

// A failed read with nothing to show is an error; with an earlier answer the facts stay and say their age.
const unread = computed<boolean>(() => props.panelState === 'error' && !props.connection);
const readable = computed<boolean>(() => !unread.value && props.panelState !== 'loading');

// While OBS is not linked, linking it is the one thing to do on the page, so the button leads.
const linked = computed<boolean>(() => props.connection?.isEnabled === true);

const { channelId } = useCurrentChannel();
const save = useObsSaveConnection(channelId);
const refused = computed<boolean>(() => addressRefused(props.connection));

// The reason a connection failed, or its address, when the bot has them. A refused address has its own notice.
const linkMeta = computed<string | undefined>(() => {
  if (link.value.dot === 'bad' && !refused.value)
    return props.connection?.lastError ?? undefined;

  const host = props.connection?.host;
  const port = props.connection?.port;

  if (!host)
    return undefined;

  return port
    ? `${host}:${port}`
    : host;
});

// Only the way the bot connects changes: the address, the password and the event kinds stay stored.
function moveToBridge(): void {
  if (!props.connection) return;

  save.mutate({
    mode: 'bridge',
    host: props.connection.host,
    port: props.connection.port,
    password: null,
    eventSubscriptionsMask: props.connection.eventSubscriptionsMask,
    isEnabled: true,
  }, { onError: toastObsError });
}
</script>

<template>
  <section
    data-obs-connection
    :aria-label="$t('dashboard.obs.connection.title')"
    class="flex min-h-12 flex-wrap items-center gap-x-5 gap-y-2 rounded-lg border border-border bg-card px-3 py-2"
  >
    <template v-if="unread">
      <p class="text-sm text-muted-foreground">{{ $t('dashboard.obs.connection.loadError') }}</p>
      <Button
        class="ms-auto"
        variant="outline"
        size="sm"
        @click="$emit('retry')"
      >
        {{ $t('common.panel.retry') }}
      </Button>
    </template>
    <Skeleton v-else-if="panelState === 'loading'" class="h-5 w-72" />
    <template v-else>
      <ObsLinkFacts
        :link="link"
        :link-meta="linkMeta"
        :bridge="bridgeRow"
        :bridge-count="Number(bridge?.instanceCount ?? 0)"
        :stale-since="staleSince"
      />
      <Button
        v-if="staleSince !== null"
        class="ms-auto"
        variant="outline"
        size="sm"
        @click="$emit('retry')"
      >
        {{ $t('common.panel.retry') }}
      </Button>
      <Button
        v-if="can('obs:config:write')"
        data-obs-edit-connection
        :class="staleSince === null
          ? 'ms-auto'
          : ''"
        size="sm"
        :variant="linked
          ? 'outline'
          : 'default'"
        @click="editing = true"
      >
        <Settings aria-hidden="true" />
        {{ $t(linked
          ? 'dashboard.obs.connection.edit'
          : 'dashboard.obs.connection.link') }}
      </Button>
    </template>
  </section>
  <DirectAddressNotice
    v-if="refused && readable"
    app="OBS"
    :address="linkMeta ?? ''"
    :pending="save.isPending.value"
    :may-fix="can('obs:config:write')"
    @bridge="moveToBridge"
  />
  <ObsSetupGuide
    v-else-if="connection && readable"
    :connection="connection"
    :unreachable="unreachable"
    @retest="$emit('retry')"
  />
  <ObsConnectionForm v-model:open="editing" :connection="connection" />
</template>
