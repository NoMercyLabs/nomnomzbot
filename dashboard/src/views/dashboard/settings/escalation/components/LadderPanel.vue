<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The ladder: one row per rung, each with the offense number it starts at, the action it takes and, for a
// timeout, how long. A refusal from the bot lands under the rung it names. The step count stays inside the limits.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import Plus from '~icons/nnz/add';

import type { EscalationPolicy } from '@/api/escalationPolicy';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import RowEditDelete from '@/components/layout/RowEditDelete.vue';
import RowGroup from '@/components/layout/RowGroup.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import DurationInput from '@/components/layout/DurationInput.vue';
import { Button } from '@/components/ui/button';
import { FieldError } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';

import {
  nextStep,
  stepActions,
  withAction,
  type DraftStep,
  type EscalationDraft,
  type StepAction,
} from '../escalationDraft';

const props = defineProps<{
  limits: EscalationPolicy['limits'];
  errors: Partial<Record<string, string>>;
}>();

const draft = defineModel<EscalationDraft>({ required: true });
const { t } = useI18n();
const { can } = useCan();

const options = computed(() =>
  stepActions.map((value) => ({
    value,
    label: t(`dashboard.settings.escalation.actions.${value}`),
  })),
);
const canAdd = computed(() => draft.value.ladder.length < Number(props.limits.maxLadderSteps));
const canRemove = computed(() => draft.value.ladder.length > Number(props.limits.minLadderSteps));

function stepErrors(index: number): string[] {
  const keys = ['atOffense', 'action', 'timeoutSeconds'] as const;

  return keys
    .map((key) => props.errors[`ladder[${index}].${key}`])
    .filter((message): message is string => message !== undefined);
}

function setOffense(step: DraftStep, typed: string | number): void {
  step.atOffense = Number(typed);
}

function setAction(index: number, action: StepAction): void {
  draft.value.ladder[index] = withAction(
    draft.value.ladder[index]!,
    action,
    draft.value.defaultTimeoutSeconds,
  );
}

function addStep(): void {
  draft.value.ladder.push(nextStep(draft.value));
}

function removeStep(index: number): void {
  draft.value.ladder.splice(index, 1);
}
</script>

<template>
  <PanelCard
    tier="quiet"
    pad
    data-group="ladder"
    :title="$t('dashboard.settings.escalation.ladder.title')"
    :description="$t('dashboard.settings.escalation.ladder.description')"
  >
    <InlineNotice v-if="errors.ladder"
                  data-row-error
                  tone="error"
                  compact
                  class="mb-2"
    >
      {{ errors.ladder }}
    </InlineNotice>
    <RowGroup>
      <div
        v-for="(step, index) in draft.ladder"
        :key="index"
        :data-step="index"
        class="min-h-11 rounded-lg px-3 py-2"
      >
        <div class="flex flex-wrap items-center gap-3">
          <label class="flex items-center gap-2 text-sm font-medium">
            {{ $t("dashboard.settings.escalation.ladder.atOffense") }}
            <Input
              type="number"
              inputmode="numeric"
              data-step-field="atOffense"
              class="w-20 text-end"
              :model-value="step.atOffense"
              :min="1"
              :aria-invalid="errors[`ladder[${index}].atOffense`] ? 'true' : undefined"
              @update:model-value="setOffense(step, $event)"
            />
          </label>
          <SegmentedControl
            :model-value="step.action"
            :label="$t('dashboard.settings.escalation.ladder.action')"
            :options="options"
            @update:model-value="setAction(index, $event)"
          />
          <DurationInput
            v-if="step.action === 'timeout'"
            :model-value="step.timeoutSeconds ?? 0"
            data-step-field="timeoutSeconds"
            class="w-24 text-end"
            :aria-label="$t('dashboard.settings.escalation.ladder.timeoutSeconds')"
            :min="Number(limits.minTimeoutSeconds)"
            :max="Number(limits.maxTimeoutSeconds)"
            @update:model-value="step.timeoutSeconds = $event"
          />
          <!-- A rung edits inline, so the row has no Edit; the shared Delete shows while a rung may go. -->
          <RowEditDelete
            class="ms-auto"
            :edit-label="$t('dashboard.settings.escalation.ladder.remove')"
            :delete-label="$t('dashboard.settings.escalation.ladder.remove')"
            :editable="false"
            :deletable="canRemove"
            @delete="removeStep(index)"
          />
        </div>
        <FieldError
          v-for="message in stepErrors(index)"
          :key="message"
          data-row-error
          class="mt-1"
        >
          {{ message }}
        </FieldError>
      </div>
    </RowGroup>
    <Button
      v-if="can('moderation:escalation:write')"
      variant="outline"
      size="sm"
      class="mt-3"
      data-action="add-step"
      :disabled-reason="canAdd ? undefined : $t('common.off.listFull')"
      @click="addStep"
    >
      <Plus class="size-5" />
      {{ $t("dashboard.settings.escalation.ladder.add") }}
    </Button>
  </PanelCard>
</template>
