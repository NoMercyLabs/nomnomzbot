<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// After a delete the channel is only hidden until the bot removes it for good. This row says until when, what happens
// to its paid plan, and offers the way back. The bot lists a deleted channel to its owner only, who may restore it.
import { computed } from 'vue';

import ActionRow from '@/components/layout/ActionRow.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import RowText from '@/components/layout/RowText.vue';
import { Button } from '@/components/ui/button';
import { usePaidPlanText, type PaidPlanEnd } from '@/composables/usePaidPlanText';
import { useTime } from '@/composables/useTime';

const props = defineProps<{
  name?: string;
  permanentAfter: string;
  busy: boolean;
  primary?: boolean;
  paidPlan?: PaidPlanEnd | null;
}>();

defineEmits<{ restore: [] }>();

const paidPlanText = usePaidPlanText();
const time = useTime();
const until = computed(() =>
  time.dateTime(props.permanentAfter));
</script>

<template>
  <ActionRow data-slot="deleted-channel">
    <template #text>
      <RowText
        :title="name ?? $t('frame.channel.deleted.title')"
        :description="$t('frame.channel.deleted.help', { when: until })"
      />
      <InlineNotice
        v-if="paidPlan?.state === 'running'"
        data-paid-plan
        tone="warning"
        compact
        class="mt-1"
      >
        {{ paidPlanText('deleted', paidPlan) }}
      </InlineNotice>
      <p v-else-if="paidPlan" data-paid-plan class="m-0 text-sm text-balance text-muted-foreground">
        {{ paidPlanText('deleted', paidPlan) }}
      </p>
    </template>
    <Button
      data-restore
      :variant="primary ? 'default' : 'outline'"
      :disabled="busy"
      @click="$emit('restore')"
    >
      {{ $t('frame.channel.deleted.restore') }}
    </Button>
  </ActionRow>
</template>
