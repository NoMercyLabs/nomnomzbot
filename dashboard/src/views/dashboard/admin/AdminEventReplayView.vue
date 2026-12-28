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
// Event replay: an operator re-applies the journal events of one channel and one time window to one
// projection. A preview counts the events first and replays nothing. The replay runs only on that
// counted number, after a confirm dialog names the channel, the projection and the count. The list of
// executed replays comes from the audit log and reloads when the admin hub reports a finished replay.
import { useLocalStorage } from '@vueuse/core';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useReplayableProjections,
  useReplayExecute,
  useReplayHistory,
  useReplayPreview,
  type ReplayScope,
} from '@/api/adminEventReplay';
import DateTime from '@/components/layout/DateTime.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import FormDialog from '@/components/layout/FormDialog.vue';
import PageActionFooter from '@/components/layout/PageActionFooter.vue';
import PageBody from '@/components/layout/PageBody.vue';
import PageHeader from '@/components/layout/PageHeader.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { merge } from '@/lib/array';
import { claimError } from '@/lib/errors';
import { newestFirst } from '@/lib/order';
import { usePanelState } from '@/composables/usePanelState';
import { usePlatformCan } from '@/composables/usePlatformCan';

import AuditFilterPicker, { type AuditPickerOption } from './components/AuditFilterPicker.vue';
import { useChannelPickSearch } from './components/channelPickSearch';

const allTypes = 'all';

const { t } = useI18n();
const { can } = usePlatformCan();

const projectionName = useLocalStorage<string>('nnz.adminEventReplay.projection', '');
const broadcasterId = ref('');
const eventType = ref(allTypes);
const from = ref('');
const to = ref('');
const confirming = ref(false);
const failure = ref<string | null>(null);
const outcome = ref<string | null>(null);
const counted = ref<{ key: string; count: number } | null>(null);

const projections = useReplayableProjections();

// Replay runs on one channel, found by name; the request sends the id and the dialog names it.
const channelSearch = ref('');
const channelName = ref('');
const { options: channelOptions, settled: channelsSettled } = useChannelPickSearch(channelSearch);

function pickChannel(option: AuditPickerOption | null): void {
  broadcasterId.value = option?.id ?? '';
  channelName.value = option?.name ?? '';
}

const history = useReplayHistory();
// The newest replay first.
const historyRows = computed(() =>
  [...(history.data.value ?? [])].sort(newestFirst((row) =>
    row.occurredAt)));
const previewing = useReplayPreview();
const replaying = useReplayExecute();

const historyState = usePanelState(history, (rows) =>
  rows.length === 0);

const eventTypes = computed(() => {
  const chosen = projections.data.value?.find(
    (entry) => entry.projectionName === projectionName.value,
  );

  return chosen?.subscribedEventTypes ?? [];
});

const projectionChoices = computed(() =>
  (projections.data.value ?? []).map((entry) => ({
    value: entry.projectionName,
    label: entry.projectionName,
  })));
const eventTypeChoices = computed(() =>
  merge(
    [{ value: allTypes, label: t('dashboard.admin.eventReplay.scope.allTypes') }],
    eventTypes.value.map((entry) => ({ value: entry, label: entry })),
  ));

// A new projection subscribes to other event types, so the type goes back to all.
watch(projectionName, () => {
  eventType.value = allTypes;
});

const scope = computed(() => {
  if (
    broadcasterId.value === '' ||
    projectionName.value === '' ||
    from.value === '' ||
    to.value === ''
  )
    return null;

  return {
    broadcasterId: broadcasterId.value,
    projectionName: projectionName.value,
    fromUtc: new Date(from.value).toISOString(),
    toUtc: new Date(to.value).toISOString(),
    eventType: eventType.value === allTypes
      ? null
      : eventType.value,
  } as const satisfies ReplayScope;
});

// A count belongs to the exact scope it was taken for; any change to the scope drops it.
const confirmedCount = computed<number | null>(() => {
  const current = scope.value;

  if (current === null || counted.value === null)
    return null;

  return counted.value.key === JSON.stringify(current)
    ? counted.value.count
    : null;
});

const replayOff = computed<string | undefined>(() => {
  if (confirmedCount.value === null)
    return t('common.off.previewFirst');

  return confirmedCount.value === 0
    ? t('common.off.nothingMatches')
    : undefined;
});

const consequence = computed(() =>
  t('dashboard.admin.eventReplay.confirm.consequence', {
    count: confirmedCount.value ?? 0,
    projection: projectionName.value,
    channel: channelName.value,
    from: from.value,
    to: to.value,
  }),
);

async function runPreview(): Promise<void> {
  const current = scope.value;

  if (current === null) return;

  outcome.value = null;
  failure.value = null;

  try {
    const result = await previewing.mutateAsync(current);

    counted.value = {
      key: JSON.stringify(current),
      count: Number(result.matchingEventCount),
    };
  } catch (error: unknown) {
    claimError(error);
    counted.value = null;
    failure.value = t('dashboard.admin.eventReplay.preview.failed');
  }
}

function openConfirm(): void {
  failure.value = null;
  confirming.value = true;
}

function close(): void {
  confirming.value = false;
}

async function submit(): Promise<void> {
  const current = scope.value;
  const expectedCount = confirmedCount.value;

  if (current === null || expectedCount === null) return;

  try {
    const result = await replaying.mutateAsync({ scope: current, expectedCount });

    outcome.value = t('dashboard.admin.eventReplay.done', {
      count: Number(result.appliedCount),
      projection: result.projectionName,
    });

    counted.value = null;
    confirming.value = false;
  } catch (error: unknown) {
    claimError(error);
    failure.value = t('dashboard.admin.eventReplay.failed');
  }
}
</script>

<template>
  <PageHeader
    :title="$t('dashboard.admin.eventReplay.title')"
    :crumb="$t('dashboard.admin.crumb')"
  />
  <PageBody data-page-body>
    <PanelCard
      tier="lead"
      :title="$t('dashboard.admin.eventReplay.scope.title')"
      :description="$t('dashboard.admin.eventReplay.scope.description')"
      pad
    >
      <!-- One even grid: what to replay (channel, projection, event type) on the first row, the time window under it. -->
      <div class="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <Field>
          <FieldLabel for="replay-tenant">
            {{ $t("dashboard.admin.eventReplay.scope.channel") }}
          </FieldLabel>
          <AuditFilterPicker
            v-model:search="channelSearch"
            input-id="replay-tenant"
            data-tenant
            class="w-full"
            :picked="channelName"
            :options="channelOptions"
            :settled="channelsSettled"
            :placeholder="$t('dashboard.admin.audit.filters.tenantHint')"
            :clear-label="$t('dashboard.admin.audit.filters.tenantClear')"
            :none-text="$t('dashboard.admin.audit.filters.tenantNone')"
            @pick="pickChannel"
          />
        </Field>
        <Field>
          <FieldLabel for="replay-projection">
            {{ $t("dashboard.admin.eventReplay.scope.projection") }}
          </FieldLabel>
          <OptionSelect
            id="replay-projection"
            v-model="projectionName"
            data-projection
            class="w-full"
            :options="projectionChoices"
            :placeholder="$t('dashboard.admin.eventReplay.scope.choose')"
          />
        </Field>
        <Field>
          <FieldLabel for="replay-event-type">
            {{ $t("dashboard.admin.eventReplay.scope.eventType") }}
          </FieldLabel>
          <OptionSelect
            id="replay-event-type"
            v-model="eventType"
            data-event-type
            class="w-full"
            :options="eventTypeChoices"
          />
        </Field>
        <Field>
          <FieldLabel for="replay-from">
            {{ $t("dashboard.admin.eventReplay.scope.from") }}
          </FieldLabel>
          <Input
            id="replay-from"
            v-model="from"
            data-from
            type="datetime-local"
            class="w-full"
          />
        </Field>
        <Field>
          <FieldLabel for="replay-to">
            {{ $t("dashboard.admin.eventReplay.scope.to") }}
          </FieldLabel>
          <Input
            id="replay-to"
            v-model="to"
            data-to
            type="datetime-local"
            class="w-full"
          />
        </Field>
      </div>

      <!-- Below the tablet width the preview and the replay move into the frame's sticky action footer. -->
      <PageActionFooter v-if="can('iam:manage')" class="md:mt-4 md:gap-3">
        <Button
          variant="outline"
          data-preview
          :loading="previewing.isPending.value"
          :disabled-reason="scope === null ? $t('common.off.fillIn') : undefined"
          @click="runPreview"
        >{{ $t("dashboard.admin.eventReplay.preview.action") }}</Button>
        <Button
          data-replay
          variant="default"
          :disabled-reason="replayOff"
          @click="openConfirm"
        >{{ $t("dashboard.admin.eventReplay.replay.action") }}</Button>
        <span v-if="confirmedCount !== null" data-count class="text-sm">{{
          $t("dashboard.admin.eventReplay.preview.count", { count: confirmedCount })
        }}</span>
        <InlineNotice v-if="failure !== null && !confirming" tone="error" compact>
          {{ failure }}
        </InlineNotice>
        <span v-if="outcome !== null" data-outcome class="text-sm">{{ outcome }}</span>
      </PageActionFooter>
    </PanelCard>

    <PanelCard
      tier="quiet"
      :title="$t('dashboard.admin.eventReplay.history.title')"
      :description="$t('dashboard.admin.eventReplay.history.description')"
      :state="historyState"
      :empty-text="$t('dashboard.admin.eventReplay.history.empty')"
      :error-text="$t('dashboard.admin.eventReplay.history.error')"
      @retry="history.refetch()"
    >
      <RowGroup>
        <SummaryRow
          v-for="row in historyRows"
          :key="String(row.id)"
          data-replay-row
          :title="row.targetResource ?? ''"
        >
          <template #meta>
            <span class="block">{{ row.justification }}</span>
            <span class="block"><DateTime :value="row.occurredAt" variant="dateTime" /></span>
          </template>
          <template #end>
            <Badge variant="outline">{{ row.outcome }}</Badge>
          </template>
        </SummaryRow>
      </RowGroup>
    </PanelCard>

    <FormDialog
      :open="confirming"
      :title="$t('dashboard.admin.eventReplay.confirm.title')"
      :description="consequence"
      :action="$t('dashboard.admin.eventReplay.confirm.action')"
      :pending="replaying.isPending.value"
      :error="failure ?? undefined"
      @update:open="close"
      @submit="submit"
    />
  </PageBody>
</template>
