<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The sign-ins that lead to the person's one account. The main sign-in cannot be unlinked; any other asks first.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useMyIdentities,
  useSetPrimaryIdentity,
  useUnlinkIdentity,
  type LinkedIdentity,
} from '@/api/viewerAccount';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import ConnectionRow from '@/components/layout/ConnectionRow.vue';
import ListSort from '@/components/layout/ListSort.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';
import { humanize } from '@/lib/text';

import LinkAccountActions from './LinkAccountActions.vue';

const { t, te } = useI18n();
const time = useTime();

const identities = useMyIdentities();
const unlink = useUnlinkIdentity();
const setPrimary = useSetPrimaryIdentity();
const state = usePanelState(identities, (rows) =>
  rows.length === 0);
const target = ref<LinkedIdentity | null>(null);

function providerName(provider: string): string {
  const key = `viewer.account.accounts.provider.${provider}`;

  return te(key)
    ? t(key)
    : humanize(provider);
}

function nameOf(row: LinkedIdentity): string {
  return row.providerDisplayName ?? row.providerUsername;
}

type AccountSort = 'name' | 'created';

const sort = useListSortControl<AccountSort>('viewer-linked-accounts', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
]);

const chosen = computed<LinkedIdentity[]>(() =>
  sort.sorted(identities.data.value ?? [], (row, key) =>
    key === 'name'
      ? providerName(row.provider)
      : Date.parse(row.linkedAt)));

// The main sign-in stays first in either order; the sort keeps its order inside each part.
const rows = computed<LinkedIdentity[]>(() =>
  [...chosen.value].sort((left, right) => Number(right.isPrimary) - Number(left.isPrimary)));

const linkedProviders = computed<string[]>(() =>
  rows.value.map((row) => row.provider));

function confirmUnlink(): void {
  const id = target.value?.id;

  if (!id) return;

  unlink.mutate(id, {
    onSuccess: () => {
      target.value = null;
    },
  });
}
</script>

<template>
  <PanelCard
    :title="$t('viewer.account.accounts.title')"
    :description="$t('viewer.account.accounts.description')"
    :state="state"
    :empty-text="$t('viewer.account.accounts.empty')"
    :error-text="$t('viewer.account.accounts.error')"
    data-viewer-accounts
    :error="identities.error.value"
    @retry="identities.refetch()"
  >
    <template #actions>
      <ListSort v-bind="sort.control.value" :row-count="rows.length" />
    </template>
    <RowGroup>
      <ConnectionRow
        v-for="row in rows"
        :key="row.id"
        :provider="row.provider"
        :name="providerName(row.provider)"
        state="connected"
        :account="nameOf(row)"
        :detail="$t('viewer.account.accounts.linked', { date: time.date(row.linkedAt) })"
        data-viewer-account-row
      >
        <template v-if="row.isPrimary" #detail>
          <Badge variant="secondary">
            {{ $t('viewer.account.accounts.primary') }}
          </Badge>
        </template>
        <template v-if="!row.isPrimary" #actions>
          <Button variant="ghost"
                  size="sm"
                  data-make-main
                  :disabled="setPrimary.isPending.value"
                  :loading="setPrimary.isPending.value && setPrimary.variables.value === row.id"
                  @click="setPrimary.mutate(row.id)"
          >
            {{ $t('viewer.account.accounts.makeMain') }}
          </Button>
          <Button variant="outline"
                  size="sm"
                  data-unlink
                  @click="target = row"
          >
            {{ $t('viewer.account.accounts.unlink') }}
          </Button>
        </template>
      </ConnectionRow>
    </RowGroup>
    <LinkAccountActions class="mt-3" :linked="linkedProviders" />
  </PanelCard>

  <ConfirmDialog
    :open="target !== null"
    :title="$t('viewer.account.accounts.unlinkTitle', { name: target ? nameOf(target) : '' })"
    :description="$t('viewer.account.accounts.unlinkDescription')"
    :consequences="[$t('viewer.account.accounts.unlinkConsequence')]"
    :action="$t('viewer.account.accounts.unlink')"
    :pending="unlink.isPending.value"
    @update:open="(open: boolean) => { if (!open) target = null; }"
    @confirm="confirmUnlink"
  />
</template>
