<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One judged message: who, the text, what the bot decided and why. The undo has no confirm; after it the row says
// what came back, and a refused undo keeps the row with the platform's reason under it.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { useOverturnDetection, type SpamDetection } from '@/api/spamCatches';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useProviderName } from '@/composables/useProviderName';
import { useTime } from '@/composables/useTime';
import { errorText } from '@/lib/errors';

import { decisionOf } from '../decision';
import { useSignNames } from '../useSignNames';

const props = defineProps<{ detection: SpamDetection }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const time = useTime();
const platformName = useProviderName();
const signNames = useSignNames();
const overturn = useOverturnDetection(channelId);

const decision = computed(() => decisionOf(props.detection));

const outcome = computed<string>(() => {
  const { overturnedAt, heldBy } = props.detection;

  if (!overturnedAt)
    return t(`dashboard.settings.spamCatches.decision.${decision.value}`);

  const when = time.relative(overturnedAt);

  // Only a punished viewer was banned, so only that row can still be held.
  if (decision.value !== 'punished' || !heldBy)
    return t(`dashboard.settings.spamCatches.undone.${decision.value}`, { when });

  const held = t(`common.heldBy.${heldBy}`);

  return t('dashboard.settings.spamCatches.undone.held', { when, held });
});

const context = computed<string>(() => {
  const { provider, signals, detectedAt } = props.detection;

  return [platformName(provider), signNames(signals), time.relative(detectedAt)]
    .filter(Boolean)
    .join(' · ');
});

const refusal = computed<string | undefined>(() =>
  overturn.error.value
    ? errorText(overturn.error.value, t)
    : undefined);

// Only a punished viewer has something to lift; every other catch is only marked as wrong.
const undoLabel = computed<string>(() =>
  decision.value === 'punished'
    ? t('dashboard.settings.spamCatches.messages.undo')
    : t('dashboard.settings.spamCatches.messages.notSpam'));
</script>

<template>
  <div :data-catch="detection.id">
    <SummaryRow :title="detection.subjectDisplayName" :detail="detection.messageText">
      <template #meta>
        <span data-catch-outcome class="block">{{ outcome }}</span>
        <span class="block">{{ context }}</span>
      </template>
      <template v-if="can('spam:detections:manage') && !detection.overturnedAt" #trailing>
        <Button
          variant="outline"
          size="sm"
          data-catch-undo
          :loading="overturn.isPending.value"
          @click="overturn.mutate(detection.id)"
        >
          {{ undoLabel }}
        </Button>
      </template>
    </SummaryRow>
    <InlineNotice
      v-if="refusal"
      compact
      tone="error"
      data-catch-refusal
      class="px-(--row-pad-x) pb-2"
    >
      {{ refusal }}
    </InlineNotice>
  </div>
</template>
