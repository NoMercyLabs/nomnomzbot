<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// How the channel gives a shoutout: whether the bot shouts out a known streamer on their first chat of a stream,
// and what it answers with: a message, or one target (pipeline, action or command) that runs instead. The
// switch saves at once. Save sends the message and the target; Use the default clears the message.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import {
  useAutoShoutout,
  useSaveAutoShoutout,
  useSaveShoutoutTemplate,
  useShoutoutTemplate,
} from '@/api/shoutoutSettings';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import type { ReplyMode } from '@/components/layout/replyMode';
import RowGroup from '@/components/layout/RowGroup.vue';
import SettingRow from '@/components/layout/SettingRow.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Button } from '@/components/ui/button';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { usePanelState } from '@/composables/usePanelState';
import { providePendingSaves } from '@/composables/usePendingSaves';
import { useSettingsDraft } from '@/composables/useSettingsDraft';
import type { UnsavedSource } from '@/composables/useUnsavedGuard';
import { sameTarget, targetFromWire, targetToWire, type PickedTarget } from '@/lib/bindingTarget';
import { errorText } from '@/lib/errors';
import { emptyReaction } from '@/lib/reactionTarget';

import SettingsPageFrame from '../components/SettingsPageFrame.vue';

const TEMPLATE_MAX = 450;

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();

const auto = useAutoShoutout(channelId);
const template = useShoutoutTemplate(channelId);
const saveAuto = useSaveAutoShoutout(channelId);
const saveTemplate = useSaveShoutoutTemplate(channelId);

const canEdit = computed<boolean>(() => can('moderation:shoutout'));
const autoState = usePanelState(auto);
const templateState = usePanelState(template);

const enabled = computed<boolean>({
  get: () => auto.data.value?.enabled ?? false,
  set: (on: boolean) => changeAuto(on),
});

function changeAuto(on: boolean): void {
  saveAuto.mutate({ enabled: on }, {
    onError: (error: Error) => toast.error(errorText(error, t)),
  });
}

const stored = computed<string>(() => template.data.value?.template ?? '');
const storedTarget = computed<PickedTarget | null>(() =>
  targetFromWire(template.data.value?.target),
);

type AnswerForm = {
  text: string;
  mode: ReplyMode;
  picked: PickedTarget | null;
};

const answer = useSettingsDraft<AnswerForm>({
  saved: () => ({
    text: stored.value,
    mode: storedTarget.value === null
      ? 'simple'
      : 'full',
    picked: storedTarget.value,
  }),
  writable: () => canEdit.value,
  send,
  refused: (error) => toast.error(errorText(error, t)),
});
const draft = answer.draft;

// A simple reply runs no target, so the choice sent is the picked target only in the full mode.
const chosenOf = (form: AnswerForm): PickedTarget | null =>
  form.mode === 'full'
    ? form.picked
    : null;
const isTargetChanged = (form: AnswerForm): boolean =>
  !sameTarget(chosenOf(form), storedTarget.value);

// The steps of a picked pipeline save with this Save.
const parts = providePendingSaves();
const ownDirty = computed<boolean>(() =>
  draft.value.text.trim() !== stored.value || isTargetChanged(draft.value));
const dirty = computed<boolean>(() => canEdit.value && (ownDirty.value || parts.dirty.value));

// The target is sent only when it changed: a request without one leaves the saved target as it is.
async function send(form: AnswerForm): Promise<void> {
  const template = form.text.trim();

  await saveTemplate.mutateAsync(isTargetChanged(form)
    ? { template, target: targetToWire(chosenOf(form)) }
    : { template });

  toast.success(t('dashboard.settings.shoutouts.saved'));
}

async function submit(): Promise<boolean> {
  const empty = emptyReaction(draft.value.mode, draft.value.picked);

  if (empty !== null) {
    toast.error(t(empty));

    return false;
  }

  if (!(await parts.saveAll()))
    return false;

  if (ownDirty.value)
    return answer.submit();

  toast.success(t('dashboard.settings.shoutouts.saved'));

  return true;
}

function useDefault(): void {
  draft.value.text = '';
  void submit();
}

const unsaved = {
  dirty: () => dirty.value,
  save: submit,
  discard: () => {
    answer.discard();
    parts.discardAll();
  },
} as const satisfies UnsavedSource;
</script>

<template>
  <SettingsPageFrame
    :crumb="$t('dashboard.settings.shoutouts.crumb')"
    :unsaved="unsaved"
    data-page-body
  >
    <PanelCard
      :title="$t('dashboard.settings.shoutouts.auto.title')"
      :description="$t('dashboard.settings.shoutouts.auto.description')"
      :state="autoState"
      :error-text="$t('dashboard.settings.shoutouts.auto.loadError')"
      :error="auto.error.value"
      @retry="auto.refetch()"
    >
      <RowGroup>
        <SettingRow
          v-model="enabled"
          data-field="autoShoutout"
          :title="$t('dashboard.settings.shoutouts.auto.label')"
          :description="$t('dashboard.settings.shoutouts.auto.help')"
          :disabled="!canEdit || saveAuto.isPending.value"
          :readonly="!canEdit"
        />
      </RowGroup>
    </PanelCard>
    <PanelCard
      tier="lead"
      pad
      :title="$t('dashboard.settings.shoutouts.message.title')"
      :description="$t('dashboard.settings.shoutouts.message.description')"
      :state="templateState"
      :error-text="$t('dashboard.settings.shoutouts.message.loadError')"
      :error="template.error.value"
      @retry="template.refetch()"
    >
      <ReplyModeField
        v-model:mode="draft.mode"
        v-model:target="draft.picked"
        :new-pipeline-name="$t('dashboard.settings.shoutouts.message.title')"
        :disabled="!canEdit"
      >
        <TemplateField
          v-model="draft.text"
          context="eventResponse"
          data-field="shoutoutTemplate"
          :label="$t('dashboard.settings.shoutouts.message.label')"
          :placeholder="$t('dashboard.settings.shoutouts.message.placeholder')"
          :maxlength="TEMPLATE_MAX"
          :rows="4"
          :disabled="!canEdit"
        />
      </ReplyModeField>
      <template v-if="canEdit && templateState === 'ready'" #footer>
        <Button
          size="sm"
          data-action="save"
          :variant="dirty ? 'default' : 'outline'"
          :loading="saveTemplate.isPending.value"
          :disabled-reason="dirty ? undefined : $t('common.off.noChanges')"
          @click="submit"
        >
          {{ $t("dashboard.settings.shoutouts.message.save") }}
        </Button>
        <Button
          variant="outline"
          size="sm"
          data-action="use-default"
          :disabled="saveTemplate.isPending.value"
          :disabled-reason="stored === '' ? $t('common.off.atDefaults') : undefined"
          @click="useDefault"
        >
          {{ $t("dashboard.settings.shoutouts.message.useDefault") }}
        </Button>
      </template>
    </PanelCard>
  </SettingsPageFrame>
</template>
