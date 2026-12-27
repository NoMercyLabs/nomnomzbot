<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The features of the channel, each with a switch. A feature outside the channel's plan shows why and cannot be
// switched on; one that needs Twitch permissions lists them. The bot flips the switch itself, so the page shows
// the state the bot answers with, never a guess.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { tierNameOf, useBillingTiers } from '@/api/billing';
import { useChannelFeatures, useToggleFeature, type ChannelFeature } from '@/api/features';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import GatedSwitch from '@/components/layout/GatedSwitch.vue';
import { Badge } from '@/components/ui/badge';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useTime } from '@/composables/useTime';
import { errorText } from '@/lib/errors';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

import { groupByArea } from './featureAreas';

const { t } = useI18n();
const time = useTime();
const { channelId } = useCurrentChannel();
const features = useChannelFeatures(channelId);
const toggle = useToggleFeature(channelId);
const tiers = useBillingTiers(channelId);

const error = ref<string | undefined>(undefined);
const busyKey = ref<string | undefined>(undefined);

const rows = computed(() => features.data.value ?? []);
const areas = computed(() => groupByArea(rows.value));

const state = computed<PanelState>(() => {
  if (features.isError.value)
    return 'error';

  if (features.isPending.value)
    return 'loading';

  return rows.value.length === 0
    ? 'empty'
    : 'ready';
});

function scopeLine(feature: ChannelFeature): string {
  return t('dashboard.settings.features.scopes', { scopes: feature.requiredScopes.join(', ') });
}

function since(feature: ChannelFeature): string | undefined {
  if (!feature.isEnabled || !feature.enabledAt)
    return undefined;

  return t('dashboard.settings.features.since', { date: time.date(feature.enabledAt) });
}

// The bot sends a reason code and a plan key; a person reads a sentence and the plan's name.
function lockBadge(feature: ChannelFeature): string {
  if (feature.entitlementReason !== 'REQUIRES_TIER')
    return t('dashboard.settings.features.notAvailable');

  return tierNameOf(tiers.data.value, feature.requiredTier) ??
    t('dashboard.settings.features.upgrade');
}

function lockReason(feature: ChannelFeature): string {
  if (feature.entitlementReason === 'DEPLOYMENT')
    return t('dashboard.settings.features.locked.deployment');

  if (feature.entitlementReason !== 'REQUIRES_TIER')
    return t('dashboard.settings.features.locked.unavailable');

  const plan = tierNameOf(tiers.data.value, feature.requiredTier);

  return plan === undefined
    ? t('dashboard.settings.features.locked.higherPlan')
    : t('dashboard.settings.features.locked.plan', { plan });
}

// The plan locks only the way on: a feature that is still on can always be switched off.
function locked(feature: ChannelFeature): boolean {
  return !feature.entitled && !feature.isEnabled;
}

async function flip(feature: ChannelFeature): Promise<void> {
  if (locked(feature) || busyKey.value !== undefined) return;

  error.value = undefined;
  busyKey.value = feature.featureKey;

  try {
    await toggle.mutateAsync(feature.featureKey);
  } catch (failure) {
    error.value = errorText(failure, t);
  } finally {
    busyKey.value = undefined;
  }
}
</script>

<template>
  <SettingsPageFrame>
    <PanelCard
      data-view="features"
      pad
      :title="$t('dashboard.settings.features.title')"
      :description="$t('dashboard.settings.features.description')"
      :state="state"
      :error-text="$t('dashboard.settings.features.loadFailed')"
      :empty-text="$t('dashboard.settings.features.empty')"
      :error="features.error.value"
      @retry="features.refetch()"
    >
      <div class="flex flex-col gap-4">
        <section v-for="area in areas" :key="area.id" :data-area="area.id" class="flex flex-col gap-2">
          <h3 class="px-1 text-sm font-medium">{{ $t(`dashboard.settings.features.areas.${area.id}`) }}</h3>
          <RowGroup>
            <SummaryRow
              v-for="feature in area.features"
              :key="feature.featureKey"
              :data-feature="feature.featureKey"
              :title="feature.label"
              :detail="feature.description"
            >
              <template #title>
                <span class="flex flex-wrap items-center gap-2">
                  <span :id="`feature-${feature.featureKey}`">{{ feature.label }}</span>
                  <Badge v-if="!feature.entitled" variant="outline">
                    {{ lockBadge(feature) }}
                  </Badge>
                </span>
              </template>
              <template #meta>
                <span v-if="!feature.entitled" class="block text-sm">
                  {{ lockReason(feature) }}
                </span>
                <span v-if="feature.requiredScopes.length > 0" class="block text-sm">
                  {{ scopeLine(feature) }}
                </span>
                <span v-if="since(feature)" class="block text-sm">{{ since(feature) }}</span>
              </template>
              <template #end>
                <GatedSwitch
                  action="feature:write"
                  :model-value="feature.isEnabled"
                  :disabled="locked(feature) || busyKey !== undefined"
                  :aria-labelledby="`feature-${feature.featureKey}`"
                  @update:model-value="flip(feature)"
                />
              </template>
            </SummaryRow>
          </RowGroup>
        </section>
      </div>
      <InlineNotice v-if="error" tone="error" compact class="px-3 pt-3">{{ error }}</InlineNotice>
    </PanelCard>
  </SettingsPageFrame>
</template>
