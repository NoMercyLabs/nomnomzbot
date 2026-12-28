<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The keys of this channel, one row each: name, the start of the secret, what it may do, when it was last
// used and when it ends. A revoked key stays listed (the audit trail) and has no actions.
// A key is not a connection: its state is a lifecycle (active, expired, revoked), so this table keeps its own
// StatusBadge words and does not use ConnectionRow. The connected, not connected and needs attention words
// belong to the rows of an account the bot links to (Integrations, White-label bot).
import { useI18n } from 'vue-i18n';
import BulletList from '~icons/nnz/bullet-list';
import Rotate from '~icons/nnz/rotate';

import type { AutomationToken } from '@/api/automationTokens';
import RowEditDelete from '@/components/layout/RowEditDelete.vue';
import StatusBadge, { type StatusTone } from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
  ClampedText,
} from '@/components/ui/table';
import { useCan } from '@/composables/useCan';
import { useTime } from '@/composables/useTime';

import KeyEventsInfo from './KeyEventsInfo.vue';

const { t } = useI18n();
const { can } = useCan();

defineProps<{ tokens: readonly AutomationToken[] }>();

defineEmits<{
  steps: [token: AutomationToken];
  rotate: [token: AutomationToken];
  revoke: [token: AutomationToken];
}>();

const time = useTime();
const day = (value: string | null | undefined): string =>
  time.date(value);

// The space before the dot does not break, so a wrapped line never starts with the dot.
const actionsOf = (token: AutomationToken): string =>
  token.scopes.map((scope) => t(`dashboard.settings.apiDevices.scopes.${scope}`)).join('\u00a0· ');

function toneOf(token: AutomationToken): StatusTone {
  if (token.revokedAt !== null && token.revokedAt !== undefined)
    return 'off';

  const ends = token.expiresAt;

  return ends !== null && ends !== undefined && new Date(ends).getTime() < Date.now()
    ? 'bad'
    : 'ok';
}

function stateOf(token: AutomationToken): string {
  const tone = toneOf(token);

  if (tone === 'off')
    return 'revoked';

  return tone === 'bad'
    ? 'expired'
    : 'active';
}
</script>

<template>
  <Table stacked>
    <TableHeader>
      <TableRow class="hover:bg-transparent">
        <TableHead>{{ $t('dashboard.settings.apiDevices.columns.name') }}</TableHead>
        <TableHead>{{ $t('dashboard.settings.apiDevices.columns.scopes') }}</TableHead>
        <TableHead>{{ $t('dashboard.settings.apiDevices.columns.lastUsed') }}</TableHead>
        <TableHead>{{ $t('dashboard.settings.apiDevices.columns.expires') }}</TableHead>
        <TableHead>{{ $t('dashboard.settings.apiDevices.columns.state') }}</TableHead>
        <TableHead v-if="can('automation:tokens:write')" class="w-34" />
      </TableRow>
    </TableHeader>
    <TableBody>
      <TableRow v-for="token in tokens" :key="token.id" data-token-row :data-state="stateOf(token)">
        <!-- The words wrap, so the row's buttons stay inside the panel on a tablet. -->
        <TableCell stack="title" class="whitespace-normal">
          <ClampedText class="font-medium">{{ token.name }}</ClampedText>
          <span class="font-mono text-sm text-muted-foreground">{{ $t('dashboard.settings.apiDevices.prefixHint', { prefix: token.tokenPrefix }) }}</span>
        </TableCell>
        <TableCell class="text-sm whitespace-normal" :label="$t('dashboard.settings.apiDevices.columns.scopes')">
          <div class="min-w-0">
            <!-- The info button ends the sentence, so on a tablet the sentence has the whole column. -->
            <div class="text-balance max-md:text-right">
              <span data-token-scopes>{{ actionsOf(token) }}</span>
              <span v-if="token.scopes.includes('events')" class="ml-1 inline-flex align-middle">
                <KeyEventsInfo :name="token.name" />
              </span>
            </div>
            <span v-if="token.allowedPipelineIds.length > 0" class="block text-balance text-muted-foreground">
              {{ $t('dashboard.settings.apiDevices.pinned', { count: token.allowedPipelineIds.length }) }}
            </span>
            <span
              v-if="token.scopes.includes('invoke') && token.allowedSteps"
              data-token-steps
              class="block text-balance text-muted-foreground"
            >
              {{ $t('dashboard.settings.apiDevices.runsSteps', { count: token.allowedSteps.length }) }}
            </span>
          </div>
        </TableCell>
        <TableCell class="text-muted-foreground" :label="$t('dashboard.settings.apiDevices.columns.lastUsed')">
          {{ day(token.lastUsedAt) || $t('dashboard.settings.apiDevices.never') }}
        </TableCell>
        <TableCell class="text-muted-foreground" :label="$t('dashboard.settings.apiDevices.columns.expires')">
          {{ day(token.expiresAt) || $t('dashboard.settings.apiDevices.noExpiry') }}
        </TableCell>
        <TableCell class="whitespace-normal" :label="$t('dashboard.settings.apiDevices.columns.state')">
          <div class="min-w-0">
            <StatusBadge
              :tone="toneOf(token)"
              :label="$t(`dashboard.settings.apiDevices.state.${stateOf(token)}`)"
            />
            <span v-if="stateOf(token) === 'expired'" class="block text-sm text-balance text-muted-foreground">
              {{ $t('dashboard.settings.apiDevices.expiredHint') }}
            </span>
          </div>
        </TableCell>
        <TableCell v-if="can('automation:tokens:write')" stack="actions">
          <div v-if="stateOf(token) !== 'revoked'" class="flex justify-end gap-1">
            <Button
              v-if="stateOf(token) === 'active' && token.scopes.includes('invoke')"
              data-key-steps
              variant="ghost"
              size="icon"
              :aria-label="$t('dashboard.settings.apiDevices.steps.aria', { name: token.name })"
              @click="$emit('steps', token)"
            >
              <BulletList class="size-5" />
            </Button>
            <Button
              v-if="stateOf(token) === 'active'"
              data-rotate
              variant="ghost"
              size="icon"
              :aria-label="$t('dashboard.settings.apiDevices.rotate.aria', { name: token.name })"
              @click="$emit('rotate', token)"
            >
              <Rotate class="size-5" />
            </Button>
            <RowEditDelete
              data-revoke
              :editable="false"
              edit-label=""
              :delete-label="$t('dashboard.settings.apiDevices.revoke.aria', { name: token.name })"
              @delete="$emit('revoke', token)"
            />
          </div>
        </TableCell>
      </TableRow>
    </TableBody>
  </Table>
</template>
