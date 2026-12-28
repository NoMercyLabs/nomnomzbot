<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One connection of an account, drawn one way everywhere: the logo, the name and the connected account, a status
// dot with words, a detail line, and the buttons. It only shows. The page owns the sign-in, the mutations and the
// confirm dialog, and puts its buttons in the actions slot: one solid button per row (Connect or Reconnect when it
// is the one thing to do), Disconnect as a ghost or outline button.
import ProviderMark from './ProviderMark.vue';
import StatusBadge, { type StatusTone } from './StatusBadge.vue';
import SummaryRow from './SummaryRow.vue';

export type ConnectionState = 'connected' | 'disconnected' | 'attention';

const tones = {
  connected: 'ok',
  disconnected: 'off',
  attention: 'attention',
} as const satisfies Record<ConnectionState, StatusTone>;

const labelKeys = {
  connected: 'common.connection.connected',
  disconnected: 'common.connection.disconnected',
  attention: 'common.connection.attention',
} as const satisfies Record<ConnectionState, string>;

// label: a more exact reason than the state's own words, such as "Sign in again" for an attention row.
defineProps<{
  provider?: string;
  name: string;
  state: ConnectionState;
  account?: string;
  detail?: string;
  label?: string;
}>();
</script>

<template>
  <div
    data-slot="connection-row"
    :data-state="state"
    class="[--connection-logo:--spacing(5)] has-data-[slot=avatar]:[--connection-logo:--spacing(10)]"
  >
    <!-- The connection-logo variable is the width of the leading box: a brand logo, or an account picture. Everything
         that stands under the name starts one gap after it. -->
    <!-- On a phone the text takes the whole width beside the logo, so the state drops to its own line. -->
    <SummaryRow
      :title="name"
      :detail="detail"
      class="max-sm:flex-wrap max-sm:gap-y-1 max-sm:*:data-[slot=summary-row-text]:basis-[calc(100%-var(--connection-logo)-(--spacing(3)))]"
    >
      <template #leading>
        <!-- ProviderMark draws the brand logo or a designer icon. A row with no provider keeps an empty box,
             so every name in a list starts at the same edge. -->
        <slot name="leading">
          <ProviderMark v-if="provider" :provider="provider" />
          <span v-else data-slot="connection-logo" class="size-5 shrink-0" />
        </slot>
      </template>
      <template #title>
        <span class="flex flex-wrap items-center gap-x-3 gap-y-1">
          <span class="wrap-break-word">{{ name }}</span>
          <span v-if="account" data-slot="connection-account" class="text-sm font-normal text-muted-foreground wrap-break-word">
            {{ $t('common.connection.as', { account }) }}
          </span>
        </span>
      </template>
      <!-- The status sits at the end, before the buttons: names read down the left, states down the right. On a
           phone it stands under the text, on the same start edge. -->
      <template #end>
        <StatusBadge
          :tone="tones[state]"
          :label="label ?? $t(labelKeys[state])"
          class="shrink-0 max-sm:ml-[calc(var(--connection-logo)+(--spacing(3)))]"
        />
      </template>
      <template v-if="$slots.actions" #trailing>
        <slot name="actions" />
      </template>
    </SummaryRow>
    <!-- The row padding + the logo box + the gap (12): the lines start under the name. -->
    <div
      v-if="$slots.credential"
      data-slot="connection-credential"
      class="pr-(--row-pad-x) pb-2 pl-[calc(var(--row-pad-x)+var(--connection-logo)+(--spacing(3)))]"
    >
      <slot name="credential" />
    </div>
    <div
      v-if="$slots.detail"
      data-slot="connection-detail"
      class="pr-(--row-pad-x) pb-2 pl-[calc(var(--row-pad-x)+var(--connection-logo)+(--spacing(3)))]"
    >
      <slot name="detail" />
    </div>
  </div>
</template>
