<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The Twitch schedule: the vacation window on top, the segments below. Add segment is the one primary action;
// Cancel, Restore and Edit on a row stay quiet. The vacation has its own Save, so a typo never reaches Twitch.
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useDeleteSegment,
  useSaveScheduleSettings,
  useSchedule,
  useUpdateSegment,
  type Schedule,
  type ScheduleSegment,
  type ScheduleSettings,
} from '@/api/schedule';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowEditDelete from '@/components/layout/RowEditDelete.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import StatusBadge from '@/components/layout/StatusBadge.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';
import { usePanelState } from '@/composables/usePanelState';
import { useTime } from '@/composables/useTime';
import { useUnsavedGuard } from '@/composables/useUnsavedGuard';
import { fromLocalInput, toLocalInput } from '@/lib/time';

import CalendarLink from './CalendarLink.vue';
import SegmentDialog from './SegmentDialog.vue';

const { t } = useI18n();
const time = useTime();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const canEdit = computed(() => can('live-ops:schedule:write'));
const query = useSchedule(channelId);
const saveSettings = useSaveScheduleSettings(channelId);
const updateSegment = useUpdateSegment(channelId);

const state = usePanelState(query);
const schedule = computed<Schedule | null>(() => query.data.value ?? null);
const segments = computed<ScheduleSegment[]>(() => schedule.value?.segments ?? []);

const dialogOpen = ref(false);
const editing = ref<ScheduleSegment | null>(null);

type VacationForm = {
  on: boolean;
  start: string;
  end: string;
};

function heldVacation() {
  const held = schedule.value?.vacation;

  return {
    on: held != null,
    start: toLocalInput(held?.startTime),
    end: toLocalInput(held?.endTime),
  } as const satisfies VacationForm;
}

// The shared draft rule: a new schedule from the server replaces an untouched form, never one being typed in.
// Save vacation shows only while the window differs from what Twitch holds.
const {
  form: vacation,
  dirtyCount,
  failure,
  submit: saveVacation,
  saveToLeave,
  discard,
} = useEditorForm<VacationForm>({
  saved: heldVacation,
  send: async (draft: VacationForm): Promise<void> => {
    const body: ScheduleSettings = draft.on
      ? {
          isVacationEnabled: true,
          vacationStartTime: fromLocalInput(draft.start),
          vacationEndTime: fromLocalInput(draft.end),
        }
      : { isVacationEnabled: false };

    await saveSettings.mutateAsync(body);
  },
});

const vacationValid = computed(
  () => !vacation.value.on || (vacation.value.start !== '' && vacation.value.end > vacation.value.start),
);
const vacationDirty = computed<boolean>(() => dirtyCount.value > 0);

// A changed vacation makes another tab or page ask first. A window that cannot be sent keeps the person here,
// where the footer says what is missing.
useUnsavedGuard({
  dirty: () => canEdit.value && vacationDirty.value,
  save: async () => vacationValid.value && await saveToLeave(),
  discard,
});

const when = (iso: string): string => time.dateTime(iso);

const isCanceled = (segment: ScheduleSegment): boolean => segment.canceledUntil != null;

function addSegment(): void {
  editing.value = null;
  dialogOpen.value = true;
}

function editSegment(segment: ScheduleSegment): void {
  editing.value = segment;
  dialogOpen.value = true;
}

const removeSegment = useDeleteSegment(channelId);
const deleting = ref<ScheduleSegment | null>(null);
const deleteOpen = computed<boolean>({
  get: () => deleting.value !== null,
  set: (value: boolean) => {
    if (!value) {
      deleting.value = null;
    }
  },
});

const segmentName = (segment: ScheduleSegment): string =>
  segment.title || segment.category?.name || t('dashboard.stream.schedule.untitled');

function confirmDelete(): void {
  if (!deleting.value) return;

  removeSegment.mutate(deleting.value.id, {
    onSettled: (): void => {
      deleting.value = null;
    },
  });
}

function toggleCanceled(segment: ScheduleSegment): void {
  updateSegment.mutate({ segmentId: segment.id, change: { isCanceled: !isCanceled(segment) } });
}
</script>

<template>
  <PanelCard
    :title="t('dashboard.stream.schedule.title')"
    :description="t('dashboard.stream.schedule.description')"
    tier="lead"
    pad
    :state="state"
    :error-text="t('dashboard.stream.schedule.error')"
    :error="query.error.value"
    @retry="query.refetch()"
  >
    <div class="flex flex-col gap-6">
      <div v-if="canEdit" class="flex flex-col gap-2">
        <span class="text-sm font-medium">{{ t('dashboard.stream.schedule.vacation') }}</span>
        <RowGroup>
          <SettingRow
            v-model="vacation.on"
            :title="t('dashboard.stream.schedule.isVacationEnabled')"
            :description="t('dashboard.stream.schedule.vacationHint')"
          />
        </RowGroup>
        <div v-if="vacation.on" class="grid gap-3 sm:grid-cols-2">
          <Field>
            <FieldLabel for="vacation-start">{{ t('dashboard.stream.schedule.vacationStartTime') }}</FieldLabel>
            <Input id="vacation-start" v-model="vacation.start" type="datetime-local" />
          </Field>
          <Field>
            <FieldLabel for="vacation-end">{{ t('dashboard.stream.schedule.vacationEndTime') }}</FieldLabel>
            <Input id="vacation-end" v-model="vacation.end" type="datetime-local" />
          </Field>
        </div>
      </div>

      <div class="flex flex-col gap-2">
        <div class="flex items-center justify-between gap-2">
          <span class="text-sm font-medium">{{ t('dashboard.stream.schedule.segments') }}</span>
          <Button v-if="canEdit" data-segment-add @click="addSegment">
            {{ t('dashboard.stream.schedule.addSegment') }}
          </Button>
        </div>
        <p v-if="segments.length === 0" class="text-sm text-muted-foreground">
          {{ t('dashboard.stream.schedule.none') }}
        </p>
        <RowGroup v-else>
          <div
            v-for="segment in segments"
            :key="segment.id"
            data-segment-row
            class="flex min-h-11 flex-wrap items-center gap-3 rounded-(--row-radius) px-(--row-pad-x) py-2"
          >
            <span data-segment-title class="min-w-0 flex-1 max-md:basis-full">
              <span class="block text-sm font-medium wrap-break-word">{{
                segment.title || segment.category?.name || t('dashboard.stream.schedule.untitled')
              }}</span>
              <span class="block text-sm text-muted-foreground">
                {{
                  segment.category
                    ? t('dashboard.stream.schedule.whenIn', { when: when(segment.startTime), category: segment.category.name })
                    : when(segment.startTime)
                }}
              </span>
            </span>
            <div
              data-segment-actions
              class="flex items-center gap-3 max-md:basis-full max-md:flex-wrap"
            >
              <StatusBadge v-if="segment.isRecurring" tone="off" :label="t('dashboard.stream.schedule.weekly')" />
              <StatusBadge v-if="isCanceled(segment)" tone="off" :label="t('dashboard.stream.schedule.isCanceled')" />
              <!-- The buttons wrap as one group, so Delete never stands alone on a line. -->
              <div v-if="canEdit" data-segment-buttons class="flex flex-none items-center gap-2 max-md:ml-auto">
                <Button
                  variant="ghost"
                  size="sm"
                  data-segment-edit
                  class="max-md:h-9!"
                  @click="editSegment(segment)"
                >
                  {{ t('dashboard.stream.schedule.edit') }}
                </Button>
                <Button
                  variant="ghost"
                  size="sm"
                  data-segment-cancel
                  class="max-md:h-9!"
                  :disabled="updateSegment.isPending.value"
                  :loading="
                    updateSegment.isPending.value &&
                      updateSegment.variables.value?.segmentId === segment.id
                  "
                  @click="toggleCanceled(segment)"
                >
                  {{ isCanceled(segment) ? t('dashboard.stream.schedule.restore') : t('dashboard.stream.schedule.cancel') }}
                </Button>
                <RowEditDelete
                  :editable="false"
                  edit-label=""
                  :delete-label="t('dashboard.stream.schedule.delete')"
                  @delete="deleting = segment"
                />
              </div>
            </div>
          </div>
        </RowGroup>
      </div>

      <CalendarLink />
    </div>
    <template v-if="canEdit && vacationDirty" #footer>
      <span
        v-if="failure || !vacationValid"
        class="min-w-0 flex-1 text-sm text-muted-foreground"
        role="status"
      >
        {{ failure ?? t('dashboard.stream.schedule.vacationInvalid') }}
      </span>
      <Button
        class="ml-auto"
        variant="default"
        data-vacation-save
        :disabled="!vacationValid"
        :loading="saveSettings.isPending.value"
        @click="saveVacation"
      >
        {{ t('dashboard.stream.schedule.saveVacation') }}
      </Button>
    </template>
  </PanelCard>
  <SegmentDialog v-if="canEdit" v-model:open="dialogOpen" :segment="editing" />
  <ConfirmDialog
    v-model:open="deleteOpen"
    :title="t('dashboard.stream.schedule.deleteTitle', { name: deleting ? segmentName(deleting) : '' })"
    :description="t('dashboard.stream.schedule.deleteDescription')"
    :consequences="deleting?.isRecurring ? [t('dashboard.stream.schedule.deleteSeries')] : []"
    :action="t('dashboard.stream.schedule.deleteAction')"
    :pending="removeSegment.isPending.value"
    @confirm="confirmDelete"
  />
</template>
