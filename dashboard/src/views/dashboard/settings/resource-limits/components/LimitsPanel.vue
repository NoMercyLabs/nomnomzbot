<!--
-----------------------------------------------------------------------------
 Copyright (c) NoMercy Labs.

 This file is part of NomNomzBot. You may use, change and share it for free,
 for any noncommercial purpose, under the PolyForm Noncommercial License
 1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
 See LICENSE for details, and TRADEMARKS.md for the name and logo.

 SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-----------------------------------------------------------------------------
-->
<script setup lang="ts">
// Every limited resource of the channel with its use and its limit, grouped by kind. Resource limits and
// Billing both show it.
import { computed } from 'vue';

import { useResourceLimits } from '@/api/resourceLimits';
import PanelCard from '@/components/layout/PanelCard.vue';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';

import { groupLimits } from '../limitRows';

import LimitSection from './LimitSection.vue';

defineProps<{ tier: 'lead' | 'quiet' }>();

const { channelId } = useCurrentChannel();
const limits = useResourceLimits(channelId);
const panelState = usePanelState(limits, (items) =>
  items.length === 0);
const groups = computed(() => groupLimits(limits.data.value ?? []));
</script>

<template>
  <PanelCard
    data-panel="limits"
    :tier="tier"
    pad
    :title="$t('dashboard.settings.resourceLimits.limits.title')"
    :description="$t('dashboard.settings.resourceLimits.limits.description')"
    :state="panelState"
    :empty-text="$t('dashboard.settings.resourceLimits.limits.empty')"
    :error-text="$t('dashboard.settings.resourceLimits.limits.error')"
    :error="limits.error.value"
    @retry="limits.refetch()"
  >
    <div class="grid gap-4">
      <LimitSection
        v-if="groups.storage.length > 0"
        group="storage"
        :title="$t('dashboard.settings.resourceLimits.limits.storage.title')"
        :description="$t('dashboard.settings.resourceLimits.limits.storage.description')"
        :rows="groups.storage"
      />
      <LimitSection
        v-if="groups.allowance.length > 0"
        group="allowance"
        :title="$t('dashboard.settings.resourceLimits.limits.allowance.title')"
        :description="$t('dashboard.settings.resourceLimits.limits.allowance.description')"
        :rows="groups.allowance"
      />
      <LimitSection
        v-if="groups.perMessage.length > 0"
        group="per-message"
        per-message
        :title="$t('dashboard.settings.resourceLimits.limits.perMessage.title')"
        :description="$t('dashboard.settings.resourceLimits.limits.perMessage.description')"
        :rows="groups.perMessage"
      />
      <LimitSection
        v-if="groups.nearFree.length > 0"
        group="near-free"
        show-baseline
        :title="$t('dashboard.settings.resourceLimits.limits.nearFree.title')"
        :description="$t('dashboard.settings.resourceLimits.limits.nearFree.description')"
        :rows="groups.nearFree"
      />
    </div>
  </PanelCard>
</template>
