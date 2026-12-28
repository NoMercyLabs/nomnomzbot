<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The accounts that are restricted here because of another channel, with who asked. Lift is outline and has no
// confirm and no undo: an undone lift would be the channel's own restriction, which this list does not hold.
// The server pages newest request first; another order sorts the rows loaded so far.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useLiftSharedRestriction,
  useSharedRestrictions,
  type SharedRestriction,
} from '@/api/sharedRestrictions';
import ListPanel from '@/components/layout/ListPanel.vue';
import ListSort from '@/components/layout/ListSort.vue';
import ShowMoreFooter from '@/components/layout/ShowMoreFooter.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { errorToast, toastSuccess } from '@/composables/useActionToast';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useListSortControl } from '@/composables/useListSort';
import { usePagedRows } from '@/composables/usePagedRows';
import { useTime } from '@/composables/useTime';

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const time = useTime();

const restrictions = useSharedRestrictions(channelId);
const { rows, total, state } = usePagedRows(restrictions);
const lift = useLiftSharedRestriction(channelId);

const nameOf = (restriction: SharedRestriction) =>
  restriction.displayName ?? restriction.twitchUserId;

const sort = useListSortControl<'created' | 'name'>('shared-restrictions', () => [
  {
    value: 'created',
    label: t('listSort.keys.created'),
    newestFirst: true,
  },
  { value: 'name', label: t('listSort.keys.name') },
]);

// A request from a deleted list has no date, so it counts as the oldest.
const ordered = computed<SharedRestriction[]>(() =>
  sort.sorted(rows.value, (restriction, key) => {
    switch (key) {
      case 'name':
        return nameOf(restriction);
      case 'created':
        return Date.parse(restriction.requestedAt ?? '') || 0;
    }
  }));

// The bot deletes a list 90 days after it ended, and with it who asked.
function detailOf(restriction: SharedRestriction): string {
  const { requestedBy, requestedAt } = restriction;

  if (!requestedBy || !requestedAt)
    return t('dashboard.settings.federation.restricted.deletedList');

  const when = time.relative(requestedAt);

  return t('dashboard.settings.federation.restricted.askedBy', { name: requestedBy, when });
}

function isLifting(restriction: SharedRestriction): boolean {
  return lift.isPending.value && lift.variables.value?.twitchUserId === restriction.twitchUserId;
}

function liftRestriction(restriction: SharedRestriction): void {
  const name = nameOf(restriction);

  lift.mutate(restriction, {
    onSuccess: () =>
      toastSuccess(t('dashboard.settings.federation.restricted.done', { name })),
    onError: (error: Error) =>
      errorToast({ what: t('dashboard.settings.federation.restricted.error', { name }), error }),
  });
}
</script>

<template>
  <ListPanel
    data-view="shared-restrictions"
    one-of-several
    :title="$t('dashboard.settings.federation.restricted.title')"
    :description="$t('dashboard.settings.federation.restricted.description')"
    :count="$t('dashboard.settings.federation.restricted.count', { count: total })"
    :state="state"
    :empty-title="$t('dashboard.settings.federation.restricted.emptyTitle')"
    :empty-text="$t('dashboard.settings.federation.restricted.empty')"
    :error-text="$t('dashboard.settings.federation.restricted.loadFailed')"
    :error="restrictions.error.value"
    @retry="restrictions.refetch()"
  >
    <template #actions>
      <ListSort v-bind="sort.control.value" :row-count="rows.length" />
    </template>
    <SummaryRow
      v-for="restriction in ordered"
      :key="restriction.twitchUserId"
      :data-restriction="restriction.twitchUserId"
      :title="nameOf(restriction)"
      :detail="detailOf(restriction)"
      small-end
    >
      <template v-if="can('moderation:suspicioususer:write')" #trailing>
        <Button
          variant="outline"
          size="sm"
          :data-restriction-lift="restriction.twitchUserId"
          :loading="isLifting(restriction)"
          :disabled="lift.isPending.value"
          @click="liftRestriction(restriction)"
        >
          {{ $t("dashboard.settings.federation.restricted.lift") }}
        </Button>
      </template>
    </SummaryRow>
    <template v-if="restrictions.hasNextPage.value" #footer>
      <ShowMoreFooter :remaining="total - rows.length" @more="restrictions.fetchNextPage()" />
    </template>
  </ListPanel>
</template>
