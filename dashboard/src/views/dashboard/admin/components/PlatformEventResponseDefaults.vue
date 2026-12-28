<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The platform response to every event type: on or off, the text, and whether it is spoken. A channel that
// follows the platform default says this. Editing one opens a dialog with the counted blast radius first.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import {
  previewEventResponseDefault,
  useAdminEventResponseDefaults,
  useSaveEventResponseDefault,
  type EventResponseDefault,
  type EventResponseDefaultChange,
} from '@/api/adminPlatformDefaults';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import SummaryRow from '@/components/layout/SummaryRow.vue';
import { useEventName } from '@/views/dashboard/event-responses/components/useEventName';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Button } from '@/components/ui/button';
import { usePanelState } from '@/composables/usePanelState';
import { sortedByText } from '@/lib/order';
import { usePlatformCan } from '@/composables/usePlatformCan';
import { usePlatformDefaultListError } from '@/composables/usePlatformDefaultListError';
import { usePlatformDefaultPreview } from '@/composables/usePlatformDefaultPreview';

import PlatformDefaultPreview from './PlatformDefaultPreview.vue';
import { useApplyOffReason } from './useApplyOffReason';

const { t } = useI18n();
const eventName = useEventName();
const { can } = usePlatformCan();

const events = useAdminEventResponseDefaults();
const save = useSaveEventResponseDefault();

const editing = ref<EventResponseDefault | null>(null);
const failure = ref<string>();

const draft = ref<EventResponseDefaultChange>({
  isEnabled: false,
  message: '',
  speakWithTts: false,
});

const preview = usePlatformDefaultPreview(() =>
  previewEventResponseDefault(editing.value?.eventType ?? '', { ...draft.value }),
);

const orderedEvents = computed(() => sortedByText(events.data.value ?? [], (row) => row.eventType));

const panelState = usePanelState(events, (list: EventResponseDefault[]) =>
  list.length === 0);

const listError = usePlatformDefaultListError(() => events.error.value);

const applyOff = useApplyOffReason(preview);

const applyLabel = computed<string>(() =>
  t('dashboard.admin.platformDefaults.preview.apply', {
    channels: t(
      'dashboard.admin.platformDefaults.preview.channels',
      preview.channelsAffected.value,
    ),
  }),
);

const variableNames = computed<string>(() =>
  (editing.value?.variables ?? []).map((name) => `{${name}}`).join(' '),
);

function startEdit(row: EventResponseDefault): void {
  editing.value = row;
  failure.value = undefined;
  preview.reset();

  draft.value = {
    isEnabled: row.isEnabled,
    message: row.message ?? '',
    speakWithTts: row.speakWithTts,
  };
}

function close(): void {
  editing.value = null;
  preview.reset();
}

function change(part: Partial<EventResponseDefaultChange>): void {
  draft.value = { ...draft.value, ...part };
  preview.schedule();
}

function apply(): void {
  if (!editing.value || !preview.canApply.value) return;

  save.mutate(
    {
      eventType: editing.value.eventType,
      ...draft.value,
      confirmedChannelsAffected: preview.channelsAffected.value,
    },
    {
      onSuccess: () => {
        toast.success(t('dashboard.admin.platformDefaults.events.saved'));
        close();
      },
      onError: (error: Error) => {
        failure.value = t('dashboard.admin.platformDefaults.events.saveError', {
          reason: error.message,
        });

        void preview.request();
      },
    },
  );
}
</script>

<template>
  <PanelCard
    data-section="event-responses"
    :title="$t('dashboard.admin.platformDefaults.events.title')"
    :description="$t('dashboard.admin.platformDefaults.events.description')"
    :state="panelState"
    :error="events.error.value"
    :empty-text="$t('dashboard.admin.platformDefaults.events.empty')"
    :error-text="listError"
    @retry="events.refetch()"
  >
    <RowGroup>
      <div v-for="row in orderedEvents" :key="row.eventType" :data-event="row.eventType">
        <SummaryRow :title="eventName(row.eventType)">
          <template #meta>
            <span v-if="row.message" class="block wrap-break-word text-sm text-foreground">{{ row.message }}</span>
            <span class="flex flex-wrap gap-x-3">
              <span>{{
                $t("dashboard.admin.platformDefaults.events.following", { n: Number(row.channelsFollowing) })
              }}</span>
              <span>{{
                $t(
                  "dashboard.admin.platformDefaults.events.overrides",
                  { n: Number(row.channelsWithOwnResponse) },
                )
              }}</span>
            </span>
          </template>
          <template #end>
            <StatusBadge
              v-if="row.isEnabled"
              data-enabled
              tone="live"
              :label="$t('dashboard.admin.platformDefaults.events.enabled')"
            />
          </template>
          <template v-if="can('platform:defaults:manage')" #trailing>
            <Button variant="outline"
                    size="sm"
                    data-edit
                    @click="startEdit(row)"
            >
              {{ $t("dashboard.admin.platformDefaults.events.edit") }}
            </Button>
          </template>
        </SummaryRow>
      </div>
    </RowGroup>
  </PanelCard>

  <FormDialog
    v-if="can('platform:defaults:manage')"
    :open="editing !== null"
    :title="
      $t('dashboard.admin.platformDefaults.events.dialog.title', {
        event: editing ? eventName(editing.eventType) : '',
      })
    "
    :description="$t('dashboard.admin.platformDefaults.events.dialog.description')"
    :action="applyLabel"
    :pending="save.isPending.value"
    :disabled-reason="applyOff"
    :error="failure"
    @update:open="(open: boolean) => !open && close()"
    @submit="apply"
  >
    <LabeledSwitch
      :model-value="draft.isEnabled"
      :label="$t('dashboard.admin.platformDefaults.events.dialog.enabled')"
      waits
      @update:model-value="(value: boolean) => change({ isEnabled: value })"
    />
    <TemplateField
      :model-value="draft.message ?? ''"
      :label="$t('dashboard.admin.platformDefaults.events.dialog.message')"
      context="eventResponse"
      :event-type="editing?.eventType"
      data-field="event-message"
      :maxlength="500"
      @update:model-value="(value: string) => change({ message: value })"
    />
    <p v-if="variableNames" class="text-xs text-muted-foreground">
      {{ $t("dashboard.admin.platformDefaults.events.dialog.variables", { names: variableNames }) }}
    </p>
    <LabeledSwitch
      :model-value="draft.speakWithTts"
      waits
      :label="$t('dashboard.admin.platformDefaults.events.dialog.speak')"
      @update:model-value="(value: boolean) => change({ speakWithTts: value })"
    />
    <PlatformDefaultPreview
      v-if="preview.pending.value || preview.failed.value || preview.preview.value"
      v-model:danger-confirmed="preview.dangerConfirmed.value"
      :preview="preview.preview.value"
      :pending="preview.pending.value"
      :failed="preview.failed.value"
      @retry="preview.request()"
    />
    <p v-else class="text-sm text-muted-foreground">
      {{ $t("dashboard.admin.platformDefaults.preview.pick") }}
    </p>
  </FormDialog>
</template>
