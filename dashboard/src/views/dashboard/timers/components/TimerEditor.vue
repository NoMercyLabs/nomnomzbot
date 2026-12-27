<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The editor of one timer. The Enabled switch saves at once; every other field is a draft that Save
// sends as the changed fields only. A refused save keeps the draft and shows the bot's reason.
import Copy from '~icons/nnz/file-copy';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useToggleTimer, type Timer as TimerRow } from '@/api/liveOps';
import {
  useCreateTimer,
  useRestoreTimerDefault,
  useTimer,
  useTimerDefault,
  useUpdateTimer,
  type Timer,
} from '@/api/timers';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { Button } from '@/components/ui/button';
import PipelineDryRunButton from '@/views/dashboard/pipelines/components/PipelineDryRunButton.vue';
import ReplyDeliveryField from '@/components/layout/ReplyDeliveryField.vue';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { providePendingSaves } from '@/composables/usePendingSaves';
import { lookup } from '@/lib/array';
import { errorText } from '@/lib/errors';
import { emptyReaction } from '@/lib/reactionTarget';

import TimerCategoriesField from './TimerCategoriesField.vue';
import {
  changeOf,
  defaultChatLines,
  defaultMinutes,
  draftOf,
  problemOf,
  sameDraft,
  timerLimits,
  type TimerDraft,
} from './timerDraft';

const props = defineProps<{ row: TimerRow }>();
const emit = defineEmits<{ remove: [row: TimerRow]; duplicated: [id: string | null] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const timer = useTimer(channelId, () => props.row.id);
const update = useUpdateTimer(channelId);
const create = useCreateTimer(channelId);
const toggle = useToggleTimer(channelId);

const draft = ref<TimerDraft | null>(null);
// What the form was last loaded or saved with. A timer that changes under an edited form never overwrites the edits.
const baseline = ref<TimerDraft | null>(null);
const failure = ref<string | null>(null);
const confirmOpen = ref(false);

const edited = computed<boolean>(
  () => draft.value !== null && baseline.value !== null && !sameDraft(draft.value, baseline.value),
);
const panelState = computed<PanelState>(() => {
  if (timer.isError.value)
    return 'error';

  return draft.value === null
    ? 'loading'
    : 'ready';
});

watch(
  () => timer.data.value,
  (saved: Timer | undefined): void => {
    if (saved === undefined) return;

    if (edited.value) return;

    draft.value = draftOf(saved);
    baseline.value = draftOf(saved);
  },
  { immediate: true },
);

// The steps of a picked pipeline save with this Save and count as one change.
const parts = providePendingSaves();
const ownCount = computed<number>(() =>
  draft.value === null || timer.data.value === undefined
    ? 0
    : Object.keys(changeOf(draft.value, timer.data.value)).length,
);
const dirtyCount = computed<number>(() =>
  ownCount.value + Number(parts.dirty.value));
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.timers.editor.unsaved', { count: dirtyCount.value }),
);

const problem = computed(() =>
  draft.value === null
    ? null
    : problemOf(draft.value));
const problemText = computed<string>(() => {
  if (problem.value === 'interval')
    return t('dashboard.timers.editor.intervalProblem', timerLimits);

  if (problem.value === 'activity')
    return t('dashboard.timers.editor.activityProblem', timerLimits);

  return '';
});

function setNumber(key: 'intervalMinutes' | 'minChatActivity', value: string | number): void {
  if (draft.value !== null) {
    draft.value[key] = Number(value);
  }
}

// A refusal speaks about the reaction it saw; another pick makes it stale.
watch([() => draft.value?.mode, () => draft.value?.target], (): void => {
  failure.value = null;
});

async function save(): Promise<void> {
  if (draft.value === null || timer.data.value === undefined || dirtyCount.value === 0) return;

  if (problem.value !== null) return;

  const empty = emptyReaction(draft.value.mode, draft.value.target);

  if (empty !== null) {
    failure.value = t(empty);

    return;
  }

  failure.value = null;

  if (!(await parts.saveAll()) || ownCount.value === 0) return;

  try {
    await update.mutateAsync({
      timerId: props.row.id,
      change: changeOf(draft.value, timer.data.value),
    });

    baseline.value = { ...draft.value };
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

// The copy is saved as the timer is stored, not as the form is edited, and starts switched off so both do not post.
async function duplicate(): Promise<void> {
  const saved = timer.data.value;

  if (saved === undefined) return;

  failure.value = null;

  try {
    emit(
      'duplicated',
      await create.mutateAsync({
        name: t('dashboard.timers.editor.copyName', { name: saved.name }),
        messages: saved.messages,
        pipelineId: saved.pipelineId,
        intervalMinutes: saved.intervalMinutes,
        minChatActivity: saved.minChatActivity,
        isEnabled: false,
        fireOnce: saved.fireOnce,
        speakWithTts: saved.speakWithTts,
        replyDelivery: saved.replyDelivery,
        target: saved.target,
        categories: saved.categories,
      }),
    );
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

function discard(): void {
  failure.value = null;
  parts.discardAll();

  if (timer.data.value === undefined) return;

  draft.value = draftOf(timer.data.value);
  baseline.value = draftOf(timer.data.value);
}

function remove(): void {
  confirmOpen.value = false;
  emit('remove', props.row);
}

// Only a timer that came from a template and differs from it has something to restore.
const preview = useTimerDefault(channelId, () => props.row.id);
const restore = useRestoreTimerDefault(channelId);
const restoreOpen = ref(false);

const fieldLabels = {
  name: 'dashboard.timers.editor.name',
  messages: 'dashboard.timers.editor.messages',
  interval: 'dashboard.timers.editor.interval',
  min_chat_activity: 'dashboard.timers.editor.activity',
  enabled: 'dashboard.timers.editor.enabled',
  fire_once: 'dashboard.timers.editor.once',
  categories: 'dashboard.timers.editor.categories',
} as const satisfies Record<string, string>;

function shownValue(value: string): string {
  if (value === '')
    return t('dashboard.timers.editor.restoreNothing');

  if (value.toLowerCase() === 'true')
    return t('dashboard.timers.editor.restoreOn');

  if (value.toLowerCase() === 'false')
    return t('dashboard.timers.editor.restoreOff');

  return value;
}

const restoreLines = computed<string[]>(() =>
  (preview.data.value?.changes ?? []).map((change) => {
    const label = lookup(fieldLabels, change.field);

    return t('dashboard.timers.editor.restoreChange', {
      field: label === undefined
        ? change.field
        : t(label),
      current: shownValue(change.current),
      value: shownValue(change.default),
    });
  }),
);

// Unsaved edits are dropped first, so the form reloads with what the restore wrote.
function restoreDefault(): void {
  discard();

  restore.mutate(props.row.id, {
    onSuccess: (): void => {
      restoreOpen.value = false;
    },
  });
}
</script>

<template>
  <PanelCard
    data-timer-editor
    tier="lead"
    pad
    :title="row.name"
    :state="panelState"
    :error-text="$t('dashboard.timers.editor.error')"
    :error="timer.error.value"
    @retry="timer.refetch()"
  >
    <template #actions>
      <LabeledSwitch
        :label="$t('dashboard.timers.editor.enabled')"
        :help="$t('dashboard.timers.editor.enabledHelp')"
        :model-value="row.isEnabled"
        @update:model-value="toggle.mutate(row.id)"
      />
      <DetailClose />
    </template>
    <div v-if="draft" class="grid gap-5">
      <Field>
        <FieldLabel for="timer-name">{{ $t("dashboard.timers.editor.name") }}</FieldLabel>
        <Input
          id="timer-name"
          v-model="draft.name"
          autocomplete="off"
          :aria-label="$t('dashboard.timers.editor.name')"
        />
      </Field>

      <!-- What it posts: its lines, or what it runs (one command, action or pipeline). -->
      <ReplyModeField
        v-model:mode="draft.mode"
        v-model:target="draft.target"
        :new-pipeline-name="draft.name"
      >
        <TemplateField
          id="timer-messages"
          v-model="draft.messages"
          context="timer"
          :rows="4"
          :label="$t('dashboard.timers.editor.messages')"
          :help="$t('dashboard.timers.editor.messagesHelp')"
          :placeholder="$t('dashboard.timers.editor.messagesPlaceholder')"
        />
        <!-- Where the lines go belongs to the lines; a pipeline or a command posts through its own step. -->
        <ReplyDeliveryField v-model="draft.replyDelivery" />
      </ReplyModeField>

      <!-- When it runs: how often, and how busy chat must be. -->
      <div class="grid gap-4 md:grid-cols-2">
        <Field>
          <div class="flex items-center gap-1.5">
            <FieldLabel for="timer-interval">{{
              $t("dashboard.timers.editor.interval")
            }}</FieldLabel>
            <FieldInfo>{{
              $t("dashboard.timers.editor.intervalHelp", { minutes: defaultMinutes })
            }}</FieldInfo>
          </div>
          <Input
            id="timer-interval"
            type="number"
            :min="timerLimits.minMinutes"
            :max="timerLimits.maxMinutes"
            step="1"
            :aria-invalid="problem === 'interval'"
            :aria-label="$t('dashboard.timers.editor.interval')"
            :model-value="draft.intervalMinutes"
            @update:model-value="setNumber('intervalMinutes', $event)"
          />
        </Field>

        <Field>
          <div class="flex items-center gap-1.5">
            <FieldLabel for="timer-activity">{{
              $t("dashboard.timers.editor.activity")
            }}</FieldLabel>
            <FieldInfo>{{ $t("dashboard.timers.editor.activityHelp", { lines: defaultChatLines }) }}</FieldInfo>
          </div>
          <Input
            id="timer-activity"
            type="number"
            min="0"
            :max="timerLimits.maxActivity"
            step="1"
            :aria-invalid="problem === 'activity'"
            :aria-label="$t('dashboard.timers.editor.activity')"
            :model-value="draft.minChatActivity"
            @update:model-value="setNumber('minChatActivity', $event)"
          />
        </Field>
      </div>

      <TimerCategoriesField v-model="draft.categories" :channel-id="channelId" />

      <div class="flex flex-wrap gap-x-8 gap-y-3">
        <LabeledSwitch
          v-model="draft.fireOnce"
          :label="$t('dashboard.timers.editor.once')"
          :help="$t('dashboard.timers.editor.onceHelp')"
        />
        <LabeledSwitch
          v-model="draft.speakWithTts"
          :label="$t('dashboard.timers.editor.speak')"
          :help="$t('dashboard.timers.editor.speakHelp')"
        />
      </div>

      <InlineNotice v-if="problemText" data-timer-problem tone="error" compact>
        {{ problemText }}
      </InlineNotice>
      <InlineNotice v-else-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template #footer>
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="$t('dashboard.timers.editor.delete')"
        :discard-label="$t('dashboard.timers.editor.discard')"
        :save-label="$t('dashboard.timers.editor.save')"
        :unsaved="unsaved"
        :can-save="dirtyCount > 0 && problem === null"
        :save-reason="dirtyCount > 0 ? $t('common.off.fixFields') : undefined"
        :saving="update.isPending.value"
        :confirm-title="$t('dashboard.timers.editor.confirmTitle', { name: row.name })"
        :confirm-description="$t('dashboard.timers.editor.confirmBody')"
        :confirm-action="$t('dashboard.timers.editor.confirmAction')"
        @ask-delete="confirmOpen = true"
        @confirm-delete="remove"
        @discard="discard"
        @save="save"
      >
        <template #extra>
          <Button
            type="button"
            variant="outline"
            size="sm"
            data-timer-duplicate
            :loading="create.isPending.value"
            :disabled-reason="timer.data.value === undefined ? $t('common.off.waitForData') : undefined"
            @click="duplicate"
          >
            <Copy aria-hidden="true" />
            {{ $t("dashboard.timers.editor.duplicate") }}
          </Button>
          <Button
            v-if="restoreLines.length > 0"
            type="button"
            variant="outline"
            size="sm"
            data-timer-restore
            @click="restoreOpen = true"
          >
            {{ $t("dashboard.timers.editor.restore") }}
          </Button>
          <PipelineDryRunButton
            v-if="timer.data.value?.pipelineId"
            :pipeline-id="timer.data.value.pipelineId"
            :name="row.name"
          />
        </template>
      </EditorFooter>
      <ConfirmDialog
        v-model:open="restoreOpen"
        :title="$t('dashboard.timers.editor.restoreTitle', { name: row.name })"
        :description="$t('dashboard.timers.editor.restoreBody')"
        :consequences="restoreLines"
        :action="$t('dashboard.timers.editor.restore')"
        :pending="restore.isPending.value"
        @confirm="restoreDefault"
      />
    </template>
  </PanelCard>
</template>
