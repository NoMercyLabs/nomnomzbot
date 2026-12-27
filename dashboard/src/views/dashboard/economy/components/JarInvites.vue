<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The jar invites other channels sent to this one. Nothing shows when no invite waits.
import { computed } from 'vue';

import { useAcceptJarInvite, usePendingJarInvites } from '@/api/economy';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';

const { channelId } = useCurrentChannel();
const { can } = useCan();
const readable = computed<string | null>(() =>
  can('economy:jars:membership:accept')
    ? channelId.value
    : null);
const invites = usePendingJarInvites(readable);
const accept = useAcceptJarInvite(channelId);
</script>

<template>
  <InlineNotice
    v-if="invites.isError.value"
    class="mb-3"
    tone="error"
    compact
    :error="invites.error.value"
  >
    {{ $t('dashboard.economy.jars.invites.error') }}
  </InlineNotice>
  <PanelCard
    v-else-if="invites.data.value?.length"
    data-jar-invites
    class="mb-3 flex-none"
    :title="$t('dashboard.economy.jars.invites.title')"
  >
    <InlineNotice
      v-if="accept.isError.value"
      class="mb-2"
      tone="error"
      compact
      :error="accept.error.value"
    >
      {{ $t('dashboard.economy.jars.invites.failed') }}
    </InlineNotice>
    <SummaryRow
      v-for="invite in invites.data.value"
      :key="invite.membershipId"
      :title="invite.jarName"
      :detail="$t('dashboard.economy.jars.invites.from', { channel: invite.ownerChannelName })"
    >
      <template #trailing>
        <Button
          v-if="can('economy:jars:membership:accept')"
          data-jar-invite-accept
          variant="outline"
          size="sm"
          :loading="accept.isPending.value && accept.variables.value === invite.membershipId"
          :disabled="accept.isPending.value"
          :aria-label="$t('dashboard.economy.jars.invites.acceptNamed', { name: invite.jarName })"
          @click="accept.mutate(invite.membershipId)"
        >
          {{ $t('dashboard.economy.jars.invites.accept') }}
        </Button>
      </template>
    </SummaryRow>
  </PanelCard>
</template>
