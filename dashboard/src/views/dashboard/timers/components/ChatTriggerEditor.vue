<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The editor of one chat trigger. The Enabled switch saves at once; every other field is a draft that
// Save sends as the changed fields only. A refused save keeps the draft and shows the bot's reason.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateChatTrigger, useUpdateChatTrigger, type ChatTrigger } from '@/api/chatTriggers';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReplyDeliveryField from '@/components/layout/ReplyDeliveryField.vue';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Button } from '@/components/ui/button';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { providePendingSaves } from '@/composables/usePendingSaves';
import { errorText } from '@/lib/errors';
import { emptyReaction } from '@/lib/reactionTarget';

import { rungNames } from '@/api/permissions';
import { changeOf, draftOf, matchTypes, type ChatTriggerDraft } from './chatTriggerDraft';
import PipelineDryRunButton from '@/views/dashboard/pipelines/components/PipelineDryRunButton.vue';
import Copy from '~icons/nnz/file-copy';

const props = defineProps<{ row: ChatTrigger }>();
const emit = defineEmits<{ remove: [row: ChatTrigger]; duplicated: [id: string | null] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const update = useUpdateChatTrigger(channelId);
const create = useCreateChatTrigger(channelId);

const draft = ref<ChatTriggerDraft>(draftOf(props.row));
const failure = ref<string | null>(null);
const confirmOpen = ref(false);

// The steps of a picked pipeline save with this Save and count as one change.
const parts = providePendingSaves();
const ownCount = computed<number>(() =>
  Object.keys(changeOf(draft.value, props.row)).length);
const dirtyCount = computed<number>(() =>
  ownCount.value + Number(parts.dirty.value));
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.timers.editor.unsaved', { count: dirtyCount.value }),
);

function setCooldown(value: string | number): void {
  draft.value.cooldownSeconds = Number(value);
}

// A refusal speaks about the reaction it saw; another pick makes it stale.
watch([() => draft.value.mode, () => draft.value.target], (): void => {
  failure.value = null;
});

async function save(): Promise<void> {
  if (dirtyCount.value === 0) return;

  const empty = emptyReaction(draft.value.mode, draft.value.target);

  if (empty !== null) {
    failure.value = t(empty);

    return;
  }

  failure.value = null;

  if (!(await parts.saveAll()) || ownCount.value === 0) return;

  try {
    await update.mutateAsync({ triggerId: props.row.id, change: changeOf(draft.value, props.row) });
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

// The copy is saved as the trigger is stored, not as the form is edited. It watches the same words, so it starts
// switched off (both must not answer) and opens, ready to be changed.
async function duplicate(): Promise<void> {
  failure.value = null;

  try {
    emit(
      'duplicated',
      await create.mutateAsync({
        pattern: props.row.pattern,
        matchType: props.row.matchType,
        caseSensitive: props.row.caseSensitive,
        isEnabled: false,
        response: props.row.response,
        replyDelivery: props.row.replyDelivery,
        pipelineId: props.row.pipelineId,
        target: props.row.target,
        cooldownSeconds: props.row.cooldownSeconds,
        minPermissionLevel: props.row.minPermissionLevel,
      }),
    );
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

function toggle(): void {
  update.mutate({ triggerId: props.row.id, change: { isEnabled: !props.row.isEnabled } });
}

function discard(): void {
  failure.value = null;
  parts.discardAll();
  draft.value = draftOf(props.row);
}

function remove(): void {
  confirmOpen.value = false;
  emit('remove', props.row);
}
</script>

<template>
  <PanelCard data-trigger-editor
             tier="lead"
             pad
             cut-title
             :title="row.pattern"
  >
    <template #actions>
      <LabeledSwitch
        :label="$t('dashboard.timers.triggers.editor.enabled')"
        :help="$t('dashboard.timers.triggers.editor.enabledHelp')"
        :model-value="row.isEnabled"
        @update:model-value="toggle"
      />
      <DetailClose />
    </template>
    <div class="grid gap-5">
      <!-- What to watch for: the words and how they match are one decision, so they share a row. -->
      <div class="grid gap-3">
        <div class="grid gap-4 md:grid-cols-[2fr_1fr]">
          <Field>
            <FieldLabel for="trigger-pattern">{{ $t('dashboard.timers.triggers.editor.pattern') }}</FieldLabel>
            <Input
              id="trigger-pattern"
              v-model="draft.pattern"
              autocomplete="off"
              :aria-label="$t('dashboard.timers.triggers.editor.pattern')"
            />
          </Field>
          <Field>
            <FieldLabel>{{ $t('dashboard.timers.triggers.editor.matchType') }}</FieldLabel>
            <Select v-model="draft.matchType">
              <SelectTrigger :aria-label="$t('dashboard.timers.triggers.editor.matchType')" class="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem v-for="kind in matchTypes" :key="kind" :value="kind">
                  {{ $t(`dashboard.timers.triggers.match.${kind}`) }}
                </SelectItem>
              </SelectContent>
            </Select>
          </Field>
        </div>
        <LabeledSwitch
          v-model="draft.caseSensitive"
          :label="$t('dashboard.timers.triggers.editor.caseSensitive')"
          :help="$t('dashboard.timers.triggers.editor.caseSensitiveHelp')"
        />
      </div>

      <ReplyModeField
        v-model:mode="draft.mode"
        v-model:target="draft.target"
        :new-pipeline-name="row.pattern"
      >
        <TemplateField
          id="trigger-response"
          v-model="draft.response"
          context="command"
          :rows="3"
          :maxlength="500"
          :label="$t('dashboard.timers.triggers.editor.response')"
        />
        <ReplyDeliveryField v-model="draft.replyDelivery" />
      </ReplyModeField>

      <div class="grid gap-4 md:grid-cols-2">
        <Field>
          <div class="flex items-center gap-1.5">
            <FieldLabel for="trigger-cooldown">{{ $t('dashboard.timers.triggers.editor.cooldown') }}</FieldLabel>
            <FieldInfo>{{ $t('dashboard.timers.triggers.editor.cooldownHelp') }}</FieldInfo>
          </div>
          <Input
            id="trigger-cooldown"
            type="number"
            min="0"
            step="1"
            :aria-label="$t('dashboard.timers.triggers.editor.cooldown')"
            :model-value="draft.cooldownSeconds"
            @update:model-value="setCooldown"
          />
        </Field>

        <Field>
          <FieldLabel>{{ $t('dashboard.timers.triggers.editor.role') }}</FieldLabel>
          <Select v-model="draft.minPermissionLevel">
            <SelectTrigger :aria-label="$t('dashboard.timers.triggers.editor.role')" class="w-full">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem v-for="level in rungNames" :key="level" :value="level">
                {{ $t(`dashboard.timers.triggers.roles.${level}`) }}
              </SelectItem>
            </SelectContent>
          </Select>
        </Field>
      </div>

      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template #footer>
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="$t('dashboard.timers.editor.delete')"
        :discard-label="$t('dashboard.timers.editor.discard')"
        :save-label="$t('dashboard.timers.editor.save')"
        :unsaved="unsaved"
        :can-save="dirtyCount > 0"
        :saving="update.isPending.value"
        :confirm-title="$t('dashboard.timers.triggers.editor.confirmTitle', { name: row.pattern })"
        :confirm-description="$t('dashboard.timers.triggers.editor.confirmBody')"
        :confirm-action="$t('dashboard.timers.triggers.editor.confirmAction')"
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
            data-trigger-duplicate
            :disabled="create.isPending.value"
            @click="duplicate"
          >
            <Copy aria-hidden="true" />
            {{ $t("dashboard.timers.editor.duplicate") }}
          </Button>
          <PipelineDryRunButton
            v-if="row.pipelineId"
            :pipeline-id="row.pipelineId"
            :name="row.pattern"
          />
        </template>
      </EditorFooter>
    </template>
  </PanelCard>
</template>
