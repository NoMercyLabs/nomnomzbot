<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// Without a running prediction this is the form to start one on Twitch. While one is open it shows each
// outcome with its points and viewers, and Lock is the one primary action. Once it is locked the owner picks
// the winning outcome and Resolve is the primary action. Cancel refunds every viewer, so it is red. All three ask first.
import { useQueryClient } from '@tanstack/vue-query';
import { useIntervalFn } from '@vueuse/core';
import { computed, ref, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  predictionsKey,
  useCancelPrediction,
  useResolvePrediction,
  useStartPrediction,
  type NewPrediction,
  type Prediction,
} from '@/api/liveOps';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogTitle,
} from '@/components/ui/dialog';
import { Field, FieldLabel, FieldTitle } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { Progress } from '@/components/ui/progress';
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import Plus from '~icons/nnz/add';
import Cross from '~icons/nnz/cross';

import LockPredictionConfirm from './LockPredictionConfirm.vue';

const props = defineProps<{ prediction: Prediction | null }>();

const open = defineModel<boolean>('open', { required: true });

const MIN_OUTCOMES = 2;
const MAX_OUTCOMES = 10;
const MAX_MINUTES = 30;
const SECONDS_PER_MINUTE = 60;
const REFRESH_MS = 5000;
const PERCENT = 100;

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const { can } = useCan();
const queries = useQueryClient();
const start = useStartPrediction(channelId);
const resolve = useResolvePrediction(channelId);
const broadcasterOnly = computed(
  () => !can('live-ops:predictions:read') && !can('live-ops:predictions:write'),
);
const cancel = useCancelPrediction(channelId);

const title = ref('');
const outcomes = ref<string[]>(['', '']);
const minutes = ref('2');
const winner = ref<string | null>(null);
const confirmOpen = ref(false);
const lockOpen = ref(false);
const payOpen = ref(false);

const filledOutcomes = computed(() =>
  outcomes.value.map((text) => text.trim()).filter((text) => text !== ''),
);
const minutesValue = computed(() => Number(minutes.value));
const enoughOutcomes = computed(() => filledOutcomes.value.length >= MIN_OUTCOMES);
const durationOk = computed(
  () =>
    Number.isInteger(minutesValue.value) &&
    minutesValue.value >= 1 &&
    minutesValue.value <= MAX_MINUTES,
);
const valid = computed(
  () => title.value.trim() !== '' && enoughOutcomes.value && durationOk.value,
);
const startOff = computed<string | undefined>(() => {
  if (valid.value) return undefined;

  return title.value.trim() !== '' && enoughOutcomes.value
    ? t('common.off.fixFields')
    : t('common.off.fillIn');
});

const isLocked = computed(() => props.prediction?.status.toUpperCase() === 'LOCKED');
const winningOutcome = computed(() =>
  (props.prediction?.outcomes ?? []).find((outcome) => outcome.id === winner.value),
);
const winnerPicked = computed(() => winningOutcome.value !== undefined);
const totalPoints = computed(() =>
  (props.prediction?.outcomes ?? []).reduce(
    (sum: number, outcome) => sum + Number(outcome.channelPoints),
    0,
  ),
);

function share(points: number | string): number {
  return totalPoints.value > 0
    ? Math.round((Number(points) / totalPoints.value) * PERCENT)
    : 0;
}

function tally(points: number | string, users: number | string): string {
  return t('dashboard.home.quick.predictionTally', {
    points: t('dashboard.home.quick.predictionPoints', { count: Number(points) }),
    users: t('dashboard.home.quick.predictionUsers', { count: Number(users) }),
    percent: share(points),
  });
}

// What the pay out does, in the numbers Twitch holds now.
const payConsequences = computed(() => [
  t('dashboard.home.quick.predictionPayPool', {
    name: winningOutcome.value?.title ?? '',
    points: t('dashboard.home.quick.predictionPoints', { count: totalPoints.value }),
    users: t('dashboard.home.quick.predictionUsers', {
      count: Number(winningOutcome.value?.users ?? 0),
    }),
  }),
  t('dashboard.home.quick.predictionPayLost'),
  t('dashboard.home.quick.predictionPayFinal'),
]);

function reset(): void {
  title.value = '';
  outcomes.value = ['', ''];
  minutes.value = '2';
}

function submit(): void {
  if (!valid.value) return;

  const prediction: NewPrediction = {
    title: title.value.trim(),
    outcomes: filledOutcomes.value,
    predictionWindowSeconds: minutesValue.value * SECONDS_PER_MINUTE,
  };

  start.mutate(prediction, { onSuccess: reset });
}

function addOutcome(): void {
  outcomes.value = [...outcomes.value, ''];
}

function removeOutcome(index: number): void {
  outcomes.value = outcomes.value.filter((_text, at) => at !== index);
}

function confirmResolve(predictionId: string): void {
  payOpen.value = false;

  if (!winnerPicked.value || winner.value === null) return;

  resolve.mutate({ predictionId, winningOutcomeId: winner.value });
  winner.value = null;
}

function confirmCancel(predictionId: string): void {
  confirmOpen.value = false;
  cancel.mutate(predictionId);
}

function refresh(): void {
  void queries.invalidateQueries({ queryKey: predictionsKey(channelId.value) });
}

const ticker = useIntervalFn(refresh, REFRESH_MS, { immediate: false });

watchEffect(() => {
  if (open.value && props.prediction !== null) {
    ticker.resume();
  } else {
    ticker.pause();
  }
});
</script>

<template>
  <Dialog v-model:open="open">
    <DialogContent
      :show-close-button="false"
      class="flex max-h-[90vh] min-h-0 flex-col gap-0 overflow-hidden p-0 data-[size=default]:sm:max-w-120"
    >
      <div class="grid flex-none gap-1.5 px-6 pt-6 pb-4">
        <DialogTitle class="text-lg font-semibold">
          {{ prediction === null ? t('dashboard.home.quick.predictionStart') : prediction.title }}
        </DialogTitle>
        <DialogDescription class="text-sm text-muted-foreground">
          {{
            isLocked
              ? t('dashboard.home.quick.predictionPickIntro')
              : t('dashboard.home.quick.predictionDialogIntro')
          }}
        </DialogDescription>
      </div>

      <p v-if="broadcasterOnly" data-broadcaster-only class="px-6 pb-6 text-sm text-muted-foreground">
        {{ t('dashboard.home.quick.broadcasterOnly') }}
      </p>
      <div v-else-if="prediction === null" class="grid min-h-0 flex-1 gap-4 overflow-y-auto px-6 pb-4">
        <Field>
          <FieldLabel for="prediction-title">{{ t('dashboard.home.quick.predictionQuestion') }}</FieldLabel>
          <Input
            id="prediction-title"
            v-model="title"
            data-prediction-field="title"
            maxlength="45"
            :placeholder="t('dashboard.home.quick.predictionQuestionHint')"
          />
        </Field>

        <Field>
          <FieldTitle>{{ t('dashboard.home.quick.predictionOutcomes') }}</FieldTitle>
          <div v-for="(_text, index) in outcomes" :key="index" class="flex items-center gap-2">
            <Input
              v-model="outcomes[index]"
              :data-prediction-outcome="index"
              maxlength="25"
              :aria-label="t('dashboard.home.quick.predictionOutcomeN', { n: index + 1 })"
              :placeholder="t('dashboard.home.quick.predictionOutcomeN', { n: index + 1 })"
            />
            <Button
              v-if="outcomes.length > MIN_OUTCOMES && can('live-ops:predictions:write')"
              variant="ghost"
              size="icon"
              :aria-label="t('dashboard.home.quick.predictionRemoveOutcome', { n: index + 1 })"
              @click="removeOutcome(index)"
            >
              <Cross class="size-5" />
            </Button>
          </div>
          <p v-if="!enoughOutcomes" class="text-sm text-muted-foreground">
            {{ t('dashboard.home.quick.predictionNeedOutcomes') }}
          </p>
          <div v-if="outcomes.length < MAX_OUTCOMES && can('live-ops:predictions:write')">
            <Button variant="ghost" size="sm" class="h-(--btn-h-sm)!" @click="addOutcome">
              <Plus />
              {{ t('dashboard.home.quick.predictionAddOutcome') }}
            </Button>
          </div>
        </Field>

        <Field>
          <FieldLabel for="prediction-minutes">{{ t('dashboard.home.quick.predictionMinutes') }}</FieldLabel>
          <Input
            id="prediction-minutes"
            v-model="minutes"
            data-prediction-field="minutes"
            type="number"
            min="1"
            :max="MAX_MINUTES"
            class="w-24!"
          />
        </Field>
      </div>

      <RadioGroup
        v-else
        v-model="winner"
        :disabled="!isLocked"
        class="grid min-h-0 flex-1 gap-4 overflow-y-auto px-6 pb-4"
      >
        <div
          v-for="outcome in prediction.outcomes"
          :key="outcome.id"
          :data-prediction-result="outcome.title"
          class="grid gap-1.5"
        >
          <div class="flex items-center justify-between gap-3 text-sm">
            <span class="flex items-center gap-2 font-medium">
              <RadioGroupItem
                v-if="isLocked"
                :value="outcome.id"
                :data-prediction-pick="outcome.id"
                :aria-label="t('dashboard.home.quick.predictionPickWinner', { name: outcome.title })"
              />
              {{ outcome.title }}
            </span>
            <span class="text-muted-foreground">
              {{ tally(outcome.channelPoints, outcome.users) }}
            </span>
          </div>
          <Progress :model-value="share(outcome.channelPoints)" />
        </div>
      </RadioGroup>

      <DialogFooter class="flex-none border-t border-border px-6 py-4">
        <Button variant="outline" @click="open = false">
          {{
            prediction === null
              ? t('dashboard.home.quick.pollCancel')
              : t('dashboard.home.quick.pollClose')
          }}
        </Button>
        <Button
          v-if="prediction === null && can('live-ops:predictions:write')"
          :loading="start.isPending.value"
          :disabled-reason="startOff"
          @click="submit"
        >
          {{ t('dashboard.home.quick.predictionStartGo') }}
        </Button>
        <template v-else-if="prediction !== null && can('live-ops:predictions:write')">
          <Button variant="destructive" :loading="cancel.isPending.value" @click="confirmOpen = true">
            {{ t('dashboard.home.quick.predictionCancel') }}
          </Button>
          <Button
            v-if="isLocked"
            :loading="resolve.isPending.value"
            :disabled-reason="winnerPicked ? undefined : $t('common.off.pick')"
            @click="payOpen = true"
          >
            {{ t('dashboard.home.quick.predictionResolve') }}
          </Button>
          <Button v-else @click="lockOpen = true">
            {{ t('dashboard.home.quick.predictionLock') }}
          </Button>
        </template>
      </DialogFooter>
    </DialogContent>
  </Dialog>

  <ConfirmDialog
    v-if="prediction !== null"
    v-model:open="confirmOpen"
    :title="t('dashboard.home.quick.predictionCancelTitle')"
    :consequences="[t('dashboard.home.quick.predictionRefund')]"
    :action="t('dashboard.home.quick.predictionCancel')"
    @confirm="confirmCancel(prediction.id)"
  />
  <ConfirmDialog
    v-if="prediction !== null"
    v-model:open="payOpen"
    tone="default"
    :title="t('dashboard.home.quick.predictionPayTitle', { name: winningOutcome?.title ?? '' })"
    :description="prediction.title"
    :consequences="payConsequences"
    :action="t('dashboard.home.quick.predictionPay')"
    @confirm="confirmResolve(prediction.id)"
  />
  <LockPredictionConfirm v-model:open="lockOpen" :prediction="prediction" />
</template>
