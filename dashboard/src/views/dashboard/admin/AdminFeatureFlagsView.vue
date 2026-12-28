<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Platform feature flags. The open flag shows its settings and the channels that override it. A row has no switch:
// a change reaches many channels, so it goes through the editor, which counts them first.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useAdminFeatureFlagOverrides,
  useAdminFeatureFlags,
  type FeatureFlag,
} from '@/api/adminFeatureFlags';
import { ApiError } from '@/api/errors';
import ListSort from '@/components/layout/ListSort.vue';
import PageCreateButton from '@/components/layout/PageCreateButton.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import ResourceList from '@/components/layout/ResourceList.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { useScreenFrom } from '@/composables/useLayout';
import { useListSortControl } from '@/composables/useListSort';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';

import FeatureFlagCreateDialog from './components/FeatureFlagCreateDialog.vue';
import FeatureFlagEditor from './components/FeatureFlagEditor.vue';
import type { FlagSort } from './components/featureFlagForm';

const { t } = useI18n();
const { can } = usePlatformCan();
const flags = useAdminFeatureFlags();
const overrides = useAdminFeatureFlagOverrides();

const createOpen = ref(false);
const state = usePanelState(flags, (list) =>
  list.length === 0);
// A flag has no id; its key is the one name nothing else has.
const rows = computed(() => (flags.data.value ?? []).map((flag) => ({ ...flag, id: flag.key })));

const tablet = useScreenFrom('tablet');
const sort = useListSortControl<FlagSort>('feature-flags', () => [
  { value: 'name', label: t('listSort.keys.name') },
  {
    value: 'rollout',
    label: t('dashboard.admin.featureFlags.sortRollout'),
    newestFirst: true,
  },
]);

const loadError = computed<string | undefined>(() =>
  flags.error.value instanceof ApiError && flags.error.value.status === 403
    ? t('dashboard.admin.featureFlags.forbidden')
    : undefined);

function overrideCount(flag: FeatureFlag): number {
  return (overrides.data.value ?? []).filter((entry) => entry.flagKey === flag.key).length;
}

function detailOf(flag: FeatureFlag): string {
  const count = overrideCount(flag);
  const forced = count > 0
    ? t('dashboard.admin.featureFlags.overrideCount', { count })
    : '';
  const share = t('dashboard.admin.featureFlags.rollout', { percent: Number(flag.rolloutPercentage) });

  return [share, forced, flag.description].filter(Boolean).join(' · ');
}
</script>

<template>
  <PageHeader :title="$t('dashboard.admin.featureFlags.title')" :crumb="$t('dashboard.admin.featureFlags.crumb')">
    <template v-if="can('featureflag:write')" #actions>
      <PageCreateButton
        data-new
        :label="$t('dashboard.admin.featureFlags.newFlag')"
        @create="createOpen = true"
      />
    </template>
    <template v-if="tablet" #bar>
      <ListSort v-bind="sort.control.value" />
    </template>
  </PageHeader>
  <ResourceList
    words="dashboard.admin.featureFlags"
    pane-key="flag"
    :rows="rows"
    :state="state"
    :error="flags.error.value"
    :sort="sort"
    :sort-in-head="!tablet"
    :name-of="(flag) => flag.key"
    :detail-of="detailOf"
    :number-of="(flag) => Number(flag.rolloutPercentage)"
    :load-error="loadError"
    :can-create="can('featureflag:write')"
    @create="createOpen = true"
    @retry="flags.refetch()"
  >
    <template #end="{ row }">
      <StatusBadge
        :tone="row.isEnabledGlobally ? 'ok' : 'off'"
        :label="row.isEnabledGlobally ? $t('dashboard.admin.featureFlags.on') : $t('dashboard.admin.featureFlags.off')"
      />
    </template>
    <template #footer>
      <p data-restricted class="text-sm text-muted-foreground">{{ $t('dashboard.admin.featureFlags.restricted') }}</p>
    </template>
    <template #editor="{ row }">
      <FeatureFlagEditor :key="row.id" :flag="row" />
    </template>
  </ResourceList>
  <FeatureFlagCreateDialog v-if="can('featureflag:write')" v-model:open="createOpen" />
</template>
