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
// One account flagged in several channels. The chevron opens the detections, one line per channel.
import { ref } from 'vue';
import ChevronDown from '~icons/nnz/chevron-down';
import ChevronRight from '~icons/nnz/chevron-right';

import type { CrossTenantAbuseSignal } from '@/api/adminTrustSafety';
import DateTime from '@/components/layout/DateTime.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import UserName from '@/components/layout/UserName.vue';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
import { useProviderName } from '@/composables/useProviderName';

defineProps<{ signal: CrossTenantAbuseSignal }>();

const providerName = useProviderName();
const open = ref(false);
</script>

<template>
  <Collapsible v-model:open="open" data-signal-row>
    <SummaryRow
      :title="signal.subjectDisplayName"
      :meta="
        $t('dashboard.admin.trustSafety.signals.summary', {
          tenants: Number(signal.tenantCount),
          detections: Number(signal.detectionCount),
        })
      "
    >
      <template #title>
        <span class="flex min-w-0 items-center gap-1.5">
          <UserName
            :user-id="signal.subjectPlatformUserId"
            :platform="signal.provider"
            :name="signal.subjectDisplayName"
          />
          <span class="font-normal text-muted-foreground">{{ providerName(signal.provider) }}</span>
        </span>
      </template>
      <template #trailing>
        <CollapsibleTrigger as-child>
          <Button
            variant="ghost"
            size="icon"
            :aria-label="$t('dashboard.admin.trustSafety.signals.toggle')"
            :aria-expanded="open"
          >
            <ChevronDown v-if="open" class="size-5" aria-hidden="true" />
            <ChevronRight v-else class="size-5" aria-hidden="true" />
          </Button>
        </CollapsibleTrigger>
      </template>
    </SummaryRow>
    <CollapsibleContent>
      <ul class="mx-(--row-pad-x) mb-2 grid gap-1 border-l border-border pl-3">
        <li
          v-for="hit in signal.hits"
          :key="hit.detectionId"
          data-signal-hit
          class="flex flex-wrap gap-x-3 text-xs text-muted-foreground"
        >
          <span class="text-foreground">{{ hit.channelName }}</span>
          <span>{{ hit.reason }}</span>
          <span>{{ $t(`dashboard.admin.trustSafety.review.outcome.${hit.outcome}`) }}</span>
          <DateTime :value="hit.detectedAt" />
        </li>
      </ul>
    </CollapsibleContent>
  </Collapsible>
</template>
