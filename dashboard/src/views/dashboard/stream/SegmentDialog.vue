<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// One schedule segment: adds a new one, or changes the one it is given. A change sends only what moved.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useIsNotAffiliate } from '@/api/rewards';
import {
  useCreateSegment,
  useUpdateSegment,
  type NewSegment,
  type ScheduleSegment,
  type SegmentChange,
} from '@/api/schedule';
import type { Category } from '@/api/stream';
import FormDialog from '@/components/layout/FormDialog.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import {
  Field,
  FieldInfo,
  FieldLabel,
  FieldTitle,
} from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';
import { fromLocalInput, localTimeZone, minutesBetween, toLocalInput } from '@/lib/time';

import CategoryPicker from './CategoryPicker.vue';

const DEFAULT_MINUTES = 120;
// The segment lengths Twitch accepts, in minutes.
const MIN_MINUTES = 30;
const MAX_MINUTES = 1380;

const props = defineProps<{ segment: ScheduleSegment | null }>();
const open = defineModel<boolean>('open', { required: true });

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateSegment(channelId);
const update = useUpdateSegment(channelId);

const startTime = ref('');
const duration = ref(String(DEFAULT_MINUTES));
const title = ref('');
const gameName = ref('');
const categoryId = ref<string | null>(null);
const isRecurring = ref(false);
// Why the last save was refused. The dialog stays open with what was typed.
const failure = ref<string | undefined>(undefined);

const editing = computed(() => props.segment !== null);
// Only Affiliates and Partners may add a one-time segment, so for the others a new one stays weekly.
const onlyWeekly = useIsNotAffiliate(channelId);
const repeats = computed<boolean>({
  get: () => onlyWeekly.value || isRecurring.value,
  set: (value: boolean) => {
    isRecurring.value = value;
  },
});
// Twitch moves the start of a one-time segment only.
const startFixed = computed<boolean>(() => props.segment?.isRecurring === true);
const pending = computed(() => create.isPending.value || update.isPending.value);
const valid = computed(() => {
  const minutes = Number(duration.value);
  const allowed = Number.isInteger(minutes) && minutes >= MIN_MINUTES && minutes <= MAX_MINUTES;

  return startTime.value !== '' && allowed;
});
const zone = localTimeZone();

watch(open, (isOpen: boolean) => {
  if (!isOpen) return;

  const segment = props.segment;

  failure.value = undefined;
  startTime.value = toLocalInput(segment?.startTime);

  duration.value = segment
    ? String(minutesBetween(segment.startTime, segment.endTime))
    : String(DEFAULT_MINUTES);

  title.value = segment?.title ?? '';
  gameName.value = segment?.category?.name ?? '';
  categoryId.value = segment?.category?.id ?? null;
  isRecurring.value = segment?.isRecurring ?? false;
});

function pickCategory(category: Category): void {
  categoryId.value = category.id;
}

function close(): void {
  open.value = false;
}

function refuse(error: Error): void {
  failure.value = [errorText(error, t), ...fieldErrorLines(error)].join(' ');
}

function submit(): void {
  if (!valid.value) return;

  failure.value = undefined;

  if (props.segment === null) {
    const body: NewSegment = {
      startTime: fromLocalInput(startTime.value),
      timezone: zone,
      duration: duration.value,
      isRecurring: repeats.value,
      categoryId: categoryId.value,
      title: title.value.trim(),
    };

    create.mutate(body, { onSuccess: close, onError: refuse });

    return;
  }

  const moved = !startFixed.value && startTime.value !== toLocalInput(props.segment.startTime);
  const change: SegmentChange = {
    duration: duration.value,
    categoryId: categoryId.value,
    title: title.value.trim(),
    timezone: zone,
  };

  if (moved) {
    change.startTime = fromLocalInput(startTime.value);
  }

  update.mutate({ segmentId: props.segment.id, change }, { onSuccess: close, onError: refuse });
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="editing ? t('dashboard.stream.schedule.editSegment') : t('dashboard.stream.schedule.addSegment')"
    :description="t('dashboard.stream.schedule.segmentHint')"
    :action="t('dashboard.stream.schedule.saveSegment')"
    :pending="pending"
    :disabled-reason="valid
      ? undefined
      : t(startTime === '' ? 'common.off.fillIn' : 'common.off.fixFields')"
    :error="failure"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="segment-start">
        {{ t('dashboard.stream.schedule.startTime') }}
        <FieldInfo v-if="startFixed">
          {{ t('dashboard.stream.schedule.weeklyStartFixed') }}
        </FieldInfo>
      </FieldLabel>
      <Input
        id="segment-start"
        v-model="startTime"
        type="datetime-local"
        :disabled="startFixed"
      />
    </Field>
    <Field>
      <FieldLabel for="segment-duration">
        {{ t('dashboard.stream.schedule.duration') }}
        <FieldInfo>
          {{ t('dashboard.stream.schedule.durationRange', { min: MIN_MINUTES, max: MAX_MINUTES }) }}
        </FieldInfo>
      </FieldLabel>
      <Input
        id="segment-duration"
        v-model="duration"
        type="number"
        :min="MIN_MINUTES"
        :max="MAX_MINUTES"
      />
    </Field>
    <Field>
      <FieldLabel for="segment-title">{{ t('dashboard.stream.schedule.segmentTitle') }}</FieldLabel>
      <Input id="segment-title" v-model="title" maxlength="140" />
    </Field>
    <Field>
      <FieldTitle>{{ t('dashboard.stream.schedule.categoryId') }}</FieldTitle>
      <CategoryPicker
        v-model="gameName"
        :channel-id="channelId"
        :recent="[]"
        @picked="pickCategory"
      />
    </Field>
    <div v-if="!editing" class="flex flex-col gap-1">
      <LabeledSwitch
        v-model="repeats"
        :label="t('dashboard.stream.schedule.isRecurring')"
        :disabled="onlyWeekly"
      />
      <p v-if="onlyWeekly" class="text-sm text-muted-foreground">
        {{ t('dashboard.stream.schedule.onlyWeekly') }}
      </p>
    </div>
  </FormDialog>
</template>
