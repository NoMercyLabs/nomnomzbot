<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One known server: its name, whether it is trusted, and what a person must do about it (compare and trust it,
// answer a new key, or ask the other side to trust this server).
import { computed } from 'vue';

import type { FederationServer, FederationServerKey } from '@/api/federationPeers';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { lookup } from '@/lib/array';

import KeyFingerprint from './KeyFingerprint.vue';
import { serverName } from './serverWords';

const props = defineProps<{ server: FederationServer; canManage: boolean }>();

defineEmits<{
  trust: [];
  revoke: [];
  accept: [key: FederationServerKey];
  refuse: [key: FederationServerKey];
}>();

const states = {
  pending: { tone: 'attention', word: 'pending' },
  trusted: { tone: 'ok', word: 'trusted' },
  revoked: { tone: 'off', word: 'revoked' },
  blocked: { tone: 'bad', word: 'blocked' },
} as const satisfies Record<string, { tone: StatusTone; word: string }>;

const state = computed(() => lookup(states, props.server.trustState) ?? states.pending);
const name = computed(() => serverName(props.server));
const address = computed(() =>
  props.server.baseUrl === name.value
    ? undefined
    : props.server.baseUrl ?? undefined);
const comparable = computed(() => props.server.activeKeys.some((key) => key.fingerprint));
// A server that is no longer trusted lost its keys. When it connects again and its key is accepted, it can be
// trusted again.
const trustable = computed(() =>
  comparable.value && ['pending', 'revoked'].includes(props.server.trustState));

const sendProblem = computed(() => {
  if (!props.server.lastSendFailure || props.server.trustState !== 'trusted')
    return undefined;

  return props.server.lastSendFailure === 'peer_untrusted'
    ? 'notTrustedThere'
    : 'sendFailed';
});
</script>

<template>
  <div :data-server="server.id">
    <SummaryRow :title="name" :detail="address" stack>
      <template #trailing>
        <StatusBadge
          :tone="state.tone"
          :label="$t(`dashboard.settings.federation.servers.state.${state.word}`)"
        />
        <Button
          v-if="canManage && trustable"
          variant="outline"
          size="sm"
          data-server-trust
          @click="$emit('trust')"
        >
          {{ $t('dashboard.settings.federation.servers.trust.open') }}
        </Button>
        <Button
          v-if="canManage && server.trustState === 'trusted'"
          variant="outline"
          size="sm"
          class="text-destructive"
          data-server-revoke
          @click="$emit('revoke')"
        >
          {{ $t('dashboard.settings.federation.servers.revoke.open') }}
        </Button>
      </template>
    </SummaryRow>

    <div v-if="sendProblem || server.awaitingKeys.length > 0" class="grid gap-2 px-(--row-pad-x) pb-2">
      <InlineNotice v-if="sendProblem" tone="warning" compact data-server-send-problem>
        {{ $t(`dashboard.settings.federation.servers.${sendProblem}`, { name }) }}
      </InlineNotice>
      <InlineNotice
        v-for="key in server.awaitingKeys"
        :key="key.id"
        tone="warning"
        :data-server-new-key="key.keyId"
        :title="$t('dashboard.settings.federation.servers.newKey.title')"
      >
        <p class="m-0">{{ $t('dashboard.settings.federation.servers.newKey.description') }}</p>
        <div class="mt-2 grid gap-2">
          <KeyFingerprint
            v-for="known in server.activeKeys"
            :key="known.id"
            :label="$t('dashboard.settings.federation.servers.newKey.known')"
            :value="known.fingerprint"
          />
          <KeyFingerprint
            :label="$t('dashboard.settings.federation.servers.newKey.waiting')"
            :value="key.fingerprint"
          />
        </div>
        <template v-if="canManage" #action>
          <Button variant="ghost" size="sm" data-key-refuse @click="$emit('refuse', key)">
            {{ $t('dashboard.settings.federation.servers.newKey.refuse') }}
          </Button>
          <Button
            v-if="key.fingerprint"
            variant="outline"
            size="sm"
            data-key-accept
            @click="$emit('accept', key)"
          >
            {{ $t('dashboard.settings.federation.servers.newKey.accept') }}
          </Button>
        </template>
      </InlineNotice>
    </div>
  </div>
</template>
