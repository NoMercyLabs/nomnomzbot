<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The editor of one event reply. The Enabled switch saves at once; the message and the read-aloud switch are a
// draft that Save sends as the changed fields only. A refused save keeps the draft and shows the bot's reason.
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  useEventPresets,
  useEventResponse,
  useResetEventResponse,
  useUpdateEventResponse,
  type EventResponse,
  type EventResponseDetail,
} from '@/api/eventResponses';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import type { PanelState } from '@/composables/usePanelState';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Badge } from '@/components/ui/badge';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { boundTarget } from '@/lib/bindingTarget';
import { errorText } from '@/lib/errors';
import { emptyReaction } from '@/lib/reactionTarget';

import ReplyDeliveryField from '@/components/layout/ReplyDeliveryField.vue';
import { deliveryOf, sameDelivery } from '@/components/layout/replyMode';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import { providePendingSaves } from '@/composables/usePendingSaves';

import DefaultLineList from './DefaultLineList.vue';
import { changeOf, draftOf, sameDraft, type EventDraft } from './eventResponseDraft';
import EventResponseTestButton from './EventResponseTestButton.vue';
import { useEventName } from './useEventName';

const props = defineProps<{ row: EventResponse }>();

const { t } = useI18n();
const eventName = useEventName();
const { channelId } = useCurrentChannel();
const response = useEventResponse(channelId, () => props.row.eventType);
const presets = useEventPresets(channelId);
const update = useUpdateEventResponse(channelId);
const reset = useResetEventResponse(channelId);

const draft = ref<EventDraft | null>(null);
// What the form was last loaded or saved with. A response that changes under an edited form never overwrites the edits.
const baseline = ref<EventDraft | null>(null);
const failure = ref<string | null>(null);
// The bot posts one of the default lines until the channel has its own text; a picked line becomes that text.
// Declared before the immediate watcher below, which resets it on its first run.
const picked = ref(false);

const edited = computed<boolean>(() =>
  draft.value !== null && baseline.value !== null && !sameDraft(draft.value, baseline.value),
);
const panelState = computed<PanelState>(() => {
  if (response.isError.value)
    return 'error';

  return draft.value === null
    ? 'loading'
    : 'ready';
});

watch(
  () => response.data.value,
  (saved: EventResponseDetail | undefined): void => {
    if (saved === undefined) return;

    if (edited.value) return;

    picked.value = false;
    draft.value = draftOf(saved);
    baseline.value = draftOf(saved);
  },
  { immediate: true },
);

// The steps of a picked pipeline save with this Save and count as one change.
const parts = providePendingSaves();
const ownCount = computed<number>(() =>
  draft.value === null || response.data.value === undefined
    ? 0
    : Object.keys(changeOf(draft.value, response.data.value)).length,
);
const dirtyCount = computed<number>(() =>
  ownCount.value + Number(parts.dirty.value));
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.eventResponses.editor.unsaved', { count: dirtyCount.value }),
);
const toneLines = computed<string[]>(() => response.data.value?.toneLines ?? []);
const showDefaults = computed<boolean>(() => toneLines.value.length > 0 && !picked.value);
const fromDefault = computed<boolean>(() =>
  showDefaults.value || (props.row.followsPlatformDefault && !picked.value),
);
const linesHelp = computed<string>(() => {
  if (showDefaults.value)
    return t('dashboard.eventResponses.editor.pickHelp');

  return picked.value
    ? t('dashboard.eventResponses.editor.replaces', { count: toneLines.value.length })
    : t('dashboard.eventResponses.editor.ownHelp');
});
const variables = computed<string>(() => {
  const preset = (presets.data.value ?? []).find(
    (item): boolean => item.eventType === props.row.eventType,
  );
  const names = (preset?.variables ?? []).map((name): string => `{${name}}`).join(' ');

  return names === ''
    ? ''
    : t('dashboard.eventResponses.editor.variables', { names });
});
const resetOpen = ref(false);
const resetLoses = computed<string[]>(() => {
  const own = response.data.value?.message ?? '';
  const bound = boundTarget(response.data.value?.target, response.data.value?.pipelineId);
  const lines: string[] = [];

  if (own !== '') {
    lines.push(t('dashboard.eventResponses.editor.resetLoses', { line: own }));
  }

  if (bound !== null) {
    lines.push(t(`dashboard.eventResponses.editor.resetLosesBinding.${bound.kind}`, { action: bound.actionType ?? '' }));
  }

  // The supplied flow of an outgoing raid stops the stream, so the person reads that before they agree.
  lines.push(props.row.eventType === 'channel.raid.out'
    ? t('dashboard.eventResponses.editor.resetEndsStream')
    : t('dashboard.eventResponses.editor.resetEnabled'));

  if (response.data.value?.speakWithTts) {
    lines.push(t('dashboard.eventResponses.editor.resetSpeech'));
  }

  if (!sameDelivery(deliveryOf(response.data.value?.replyDelivery), deliveryOf(null))) {
    lines.push(t('dashboard.eventResponses.editor.resetDelivery'));
  }

  return lines;
});

async function run(work: () => Promise<void>): Promise<void> {
  failure.value = null;

  try {
    await work();
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

function toggle(isEnabled: boolean): Promise<void> {
  return run(() => update.mutateAsync({ eventType: props.row.eventType, change: { isEnabled } }));
}

// A refusal speaks about the reaction it saw; another pick makes it stale.
watch([() => draft.value?.mode, () => draft.value?.target], (): void => {
  failure.value = null;
});

async function save(): Promise<void> {
  if (draft.value === null || response.data.value === undefined || dirtyCount.value === 0) return;

  const empty = emptyReaction(draft.value.mode, draft.value.target);

  if (empty !== null) {
    failure.value = t(empty);

    return;
  }

  if (!(await parts.saveAll()) || ownCount.value === 0) return;

  const change = changeOf(draft.value, response.data.value);
  const saved = { ...draft.value };

  await run(async () => {
    await update.mutateAsync({ eventType: props.row.eventType, change });
    baseline.value = saved;
  });
}

function discard(): void {
  failure.value = null;
  picked.value = false;
  parts.discardAll();

  if (response.data.value === undefined) return;

  draft.value = draftOf(response.data.value);
  baseline.value = draftOf(response.data.value);
}

function pick(line: string): void {
  if (draft.value === null) return;

  draft.value.message = line;
  picked.value = true;
}

async function useDefault(): Promise<void> {
  baseline.value = null;
  picked.value = false;
  await run(() => reset.mutateAsync(props.row.eventType));
  resetOpen.value = false;
}
</script>

<template>
  <PanelCard
    data-event-editor
    tier="lead"
    pad
    :title="eventName(row.eventType)"
    :state="panelState"
    :error-text="$t('dashboard.eventResponses.editor.error')"
    :error="response.error.value"
    @retry="response.refetch()"
  >
    <template #actions>
      <EventResponseTestButton :event-type="row.eventType" />
      <LabeledSwitch
        :label="$t('dashboard.eventResponses.editor.enabled')"
        :help="$t('dashboard.eventResponses.editor.enabledHelp')"
        :model-value="row.isEnabled"
        @update:model-value="toggle"
      />
      <DetailClose />
    </template>
    <div v-if="draft" class="grid gap-5">
      <ReplyModeField
        v-model:mode="draft.mode"
        v-model:target="draft.target"
        :new-pipeline-name="eventName(row.eventType)"
      >
        <section class="grid gap-2" data-reply-lines>
          <div class="flex items-center gap-2">
            <h3 class="text-sm font-medium">{{ $t('dashboard.eventResponses.editor.lines') }}</h3>
            <Badge data-reply-source variant="secondary">{{
              $t(fromDefault ? 'dashboard.eventResponses.editor.defaultBadge' : 'dashboard.eventResponses.editor.ownBadge')
            }}</Badge>
          </div>
          <p class="text-sm text-muted-foreground">{{ linesHelp }}</p>
          <DefaultLineList v-if="showDefaults" :lines="toneLines" @pick="pick" />
          <TemplateField
            v-else
            v-model="draft.message"
            :label="$t('dashboard.eventResponses.editor.message')"
            :help="variables || undefined"
            :panel="false"
            context="eventResponse"
            :maxlength="500"
            :event-type="row.eventType"
          />
        </section>
        <ReplyDeliveryField v-model="draft.replyDelivery" />
        <!-- Speech belongs to a text reply; a pipeline speaks through its own step. -->
        <LabeledSwitch
          v-model="draft.speakWithTts"
          :label="$t('dashboard.eventResponses.editor.speak')"
          :help="$t('dashboard.eventResponses.editor.speakHelp')"
        />
      </ReplyModeField>

      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template #footer>
      <!-- A fixed-set item cannot be deleted: Reset takes the place of Delete at the left. -->
      <EditorFooter
        :reset-label="row.followsPlatformDefault ? undefined : $t('dashboard.eventResponses.editor.reset')"
        :resetting="reset.isPending.value"
        :discard-label="$t('dashboard.eventResponses.editor.discard')"
        :save-label="$t('dashboard.eventResponses.editor.save')"
        :unsaved="unsaved"
        :can-discard="dirtyCount > 0 || picked"
        :can-save="dirtyCount > 0"
        :saving="update.isPending.value"
        @reset="resetOpen = true"
        @discard="discard"
        @save="save"
      />
    </template>
  </PanelCard>
  <ConfirmDialog
    v-model:open="resetOpen"
    :title="$t('dashboard.eventResponses.editor.resetTitle')"
    :description="$t('dashboard.eventResponses.editor.resetDescription')"
    :consequences="resetLoses"
    :action="$t('dashboard.eventResponses.editor.reset')"
    :pending="reset.isPending.value"
    @confirm="useDefault"
  />
</template>
