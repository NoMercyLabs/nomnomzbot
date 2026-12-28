<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Whether the bot may use your data for leaderboards and analytics: one row for this channel and one for
// every channel. A row says how it stands and offers only the action that changes it. Both can be undone.
// list-order: two fixed rows, this channel before every channel.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import { activeChannelId } from '@/api/activeChannel';
import {
  useOptOutState,
  useRequestOptBackIn,
  useRequestOptOut,
  type OptOutReach,
} from '@/api/yourData';
import ActionRow from '@/components/layout/ActionRow.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import { Button } from '@/components/ui/button';
import { usePanelState } from '@/composables/usePanelState';
import { errorText } from '@/lib/errors';

const { t } = useI18n();
const optOutState = useOptOutState();
const optOut = useRequestOptOut();
const optBackIn = useRequestOptBackIn();

const state = usePanelState(optOutState, () => false);

type Change = 'stop' | 'allow';
type Row = {
  reach: OptOutReach;
  status: string;
  change?: Change;
};

function channelRow(here: boolean, every: boolean): Row {
  // Allowing this channel changes nothing while every channel is stopped, so no action is offered then.
  if (every) {
    return {
      reach: 'channel',
      status: here
        ? 'stoppedBoth'
        : 'stoppedByEvery',
    };
  }

  return here
    ? {
        reach: 'channel',
        status: 'stopped',
        change: 'allow',
      }
    : {
        reach: 'channel',
        status: 'allowed',
        change: 'stop',
      };
}

function everyRow(every: boolean): Row {
  return every
    ? {
        reach: 'every',
        status: 'stopped',
        change: 'allow',
      }
    : {
        reach: 'every',
        status: 'allowed',
        change: 'stop',
      };
}

const rows = computed<Row[]>(() => {
  const answer = optOutState.data.value;

  if (answer === undefined)
    return [];

  // A person who manages no channel has none selected. The bot reads a call without a channel as every channel.
  if (activeChannelId.value === null)
    return [everyRow(answer.everyChannel)];

  return [channelRow(answer.thisChannel, answer.everyChannel), everyRow(answer.everyChannel)];
});

const open = ref(false);
const asked = ref<{ reach: OptOutReach; change: Change }>({ reach: 'channel', change: 'stop' });
const failure = ref<string | undefined>(undefined);
const pending = computed(() => optOut.isPending.value || optBackIn.isPending.value);

function ask(reach: OptOutReach, change: Change): void {
  asked.value = { reach, change };
  failure.value = undefined;
  open.value = true;
}

async function confirm(): Promise<void> {
  const { reach, change } = asked.value;
  const request = change === 'stop'
    ? optOut
    : optBackIn;

  try {
    await request.mutateAsync(reach);
  } catch (error) {
    failure.value = errorText(error, t);
  }

  open.value = false;
}
</script>

<template>
  <PanelCard
    data-panel="opt-out"
    :title="$t('dashboard.settings.yourData.optOut.title')"
    :description="$t('dashboard.settings.yourData.optOut.description')"
    :state="state"
    :error-text="$t('dashboard.settings.yourData.optOut.loadFailed')"
    :error="optOutState.error.value"
    @retry="optOutState.refetch()"
  >
    <RowGroup>
      <ActionRow
        v-for="row in rows"
        :key="row.reach"
        :data-reach-row="row.reach"
        :title="$t(`dashboard.settings.yourData.optOut.${row.reach}.title`)"
        :description="$t(`dashboard.settings.yourData.optOut.${row.reach}.${row.status}`)"
      >
        <Button
          v-if="row.change"
          variant="outline"
          :data-change="row.change"
          :aria-label="$t(`dashboard.settings.yourData.optOut.${row.reach}.${row.change}Label`)"
          @click="ask(row.reach, row.change)"
        >
          {{ $t(`dashboard.settings.yourData.optOut.${row.change}`) }}
        </Button>
      </ActionRow>
    </RowGroup>
    <InlineNotice v-if="failure" tone="error" compact class="px-(--row-pad-x) py-3">{{ failure }}</InlineNotice>
  </PanelCard>

  <FormDialog
    v-model:open="open"
    :title="$t(`dashboard.settings.yourData.optOut.${asked.reach}.${asked.change}Title`)"
    :description="$t(`dashboard.settings.yourData.optOut.${asked.change}Description`)"
    :action="$t(`dashboard.settings.yourData.optOut.${asked.change}`)"
    :pending="pending"
    class="sm:max-w-115"
    @submit="confirm"
  />
</template>
