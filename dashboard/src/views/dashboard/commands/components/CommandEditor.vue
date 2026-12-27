<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The editor of one custom command. The Enabled switch saves at once; every other field is a draft
// that Save sends as the changed fields only. A refused save keeps the draft and shows the bot's reason.
import ChevronDown from '~icons/nnz/chevron-down';
import Copy from '~icons/nnz/file-copy';
import RotateLeft from '~icons/nnz/rotate-left';
import { computed, nextTick, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import {
  fetchCommandBlastRadius,
  useCommandPresets,
  useCreateCommand,
  useCommands,
  useResetCommandToPreset,
  useToggleCommand,
  useUpdateCommand,
  type CommandChange,
  type CommandListItem,
} from '@/api/commands';
import type { PickedTarget } from '@/lib/bindingTarget';
import ConfirmDialog from '@/components/layout/ConfirmDialog.vue';
import DetailClose from '@/components/layout/DetailClose.vue';
import EditorFooter from '@/components/layout/EditorFooter.vue';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import PanelCard from '@/components/layout/PanelCard.vue';
import ReplyDeliveryField from '@/components/layout/ReplyDeliveryField.vue';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import SegmentedControl from '@/components/layout/SegmentedControl.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Button } from '@/components/ui/button';
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from '@/components/ui/collapsible';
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
import PipelineDryRunButton from '@/views/dashboard/pipelines/components/PipelineDryRunButton.vue';
import { blastLines } from '@/views/dashboard/scripts/components/blastLines';
import { errorText } from '@/lib/errors';

import CodeScriptPicker from './CodeScriptPicker.vue';
import {
  botReplyKindList,
  changeOf,
  draftOf,
  sameDraft,
  triggerValid,
  type CommandDraft,
  type ReplyKind,
} from './commandDraft';
import { rungNames } from '@/api/permissions';
import RandomReplyDialog from './RandomReplyDialog.vue';
import type { ReplySet } from './replySet';
import { presetChanges } from './presetDiff';
import TriggerFields from './TriggerFields.vue';

const props = defineProps<{ row: CommandListItem }>();
const emit = defineEmits<{ remove: [name: string]; duplicated: [name: string] }>();

const { t, te } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateCommand(channelId);
const update = useUpdateCommand(channelId);
const toggle = useToggleCommand(channelId);
const commands = useCommands(channelId);
const presets = useCommandPresets(channelId);
const resetToPreset = useResetCommandToPreset(channelId);

const draft = ref<CommandDraft>(draftOf(props.row));
// What the form was last loaded or saved with. A row that changes under an edited form never overwrites the edits.
const baseline = ref<CommandDraft>(draftOf(props.row));
const failure = ref<string | null>(null);
const confirmOpen = ref(false);
const resetOpen = ref(false);

watch(
  () => props.row,
  (row: CommandListItem): void => {
    if (!sameDraft(draft.value, baseline.value)) return;

    draft.value = draftOf(row);
    baseline.value = draftOf(row);
  },
);

const change = computed<CommandChange>(() => changeOf(draft.value, props.row));
// The steps of a picked pipeline save with this Save and count as one change.
const parts = providePendingSaves();
const ownCount = computed<number>(() => Object.keys(change.value).length);
const dirtyCount = computed<number>(() =>
  ownCount.value + Number(parts.dirty.value));

// One short line of the cooldowns that are set, so the folded group still tells what is on.
const limitsSummary = computed<string>(() => {
  const parts: string[] = [];

  if (draft.value.cooldownSeconds > 0) {
    parts.push(t('dashboard.commands.editor.limitChat', { count: draft.value.cooldownSeconds }));
  }

  if (draft.value.userCooldownSeconds > 0) {
    parts.push(
      t('dashboard.commands.editor.limitPerson', { count: draft.value.userCooldownSeconds }),
    );
  }

  return parts.length === 0
    ? t('dashboard.commands.editor.limitsNone')
    : parts.join(' · ');
});
const unsaved = computed<string>(() =>
  dirtyCount.value === 0
    ? ''
    : t('dashboard.commands.editor.unsaved', { count: dirtyCount.value }),
);
const valid = computed(() => triggerValid(draft.value));
const random = computed<boolean>(() => draft.value.kind === 'random');
const scripted = computed<boolean>(() => draft.value.kind === 'code');

// A switch changes only the kind; an empty side starts from the other one (the text seeds the
// first reply, the first reply seeds an empty text).
function setKind(kind: ReplyKind): void {
  if (kind === 'random' && draft.value.replies.length === 0) {
    draft.value.replies = [draft.value.templateResponse];
  }

  if (kind === 'text' && draft.value.templateResponse === '') {
    draft.value.templateResponse = draft.value.replies[0] ?? '';
  }

  draft.value.kind = kind;
}

const replyTypes = computed(
  () =>
    [
      { value: 'text', label: t('dashboard.commands.editor.typeText') },
      { value: 'random', label: t('dashboard.commands.editor.typeRandomReply') },
      { value: 'code', label: t('dashboard.commands.editor.typeCode') },
    ] as const satisfies { value: string; label: string }[],
);
const kinds = ['text', 'random', 'code'] as const satisfies ReplyKind[];
const replyType = computed<string>({
  get: () => draft.value.kind,
  set: (type: string): void => {
    setKind(kinds.find((kind): boolean => kind === type) ?? 'text');
  },
});
const botReplyKindOptions = computed(() =>
  botReplyKindList.map((value) => ({
    value,
    label: t(`dashboard.commands.editor.botReplyKinds.${value}`),
  })),
);
// The reply lists of the channel's other random-reply commands, to start a list from.
const sets = computed<ReplySet[]>(() =>
  (commands.data.value ?? [])
    .filter(
      (item): boolean => item.name !== props.row.name && (item.templateResponses?.length ?? 0) > 0,
    )
    .map(
      (item) =>
        ({
          name: item.name,
          replies: item.templateResponses ?? [],
        }) as const satisfies ReplySet,
    ),
);
const repliesOpen = ref(false);
const replyCount = computed<number>(
  () => draft.value.replies.filter((line): boolean => line.trim() !== '').length,
);

function setNumber(key: 'cooldownSeconds' | 'userCooldownSeconds', value: string | number): void {
  draft.value[key] = Number(value);
}

async function save(): Promise<void> {
  if (dirtyCount.value === 0) return;

  failure.value = null;

  if (!(await parts.saveAll()) || ownCount.value === 0) return;

  try {
    await update.mutateAsync({ commandName: props.row.name, change: change.value });
    baseline.value = { ...draft.value, replies: [...draft.value.replies] };
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

function discard(): void {
  failure.value = null;
  parts.discardAll();
  draft.value = draftOf(props.row);
  baseline.value = draftOf(props.row);
}

// The preset this command was seeded from; absent for a command the channel wrote itself.
const preset = computed(() =>
  props.row.presetKey
    ? (presets.data.value ?? []).find((item): boolean => item.key === props.row.presetKey)
    : undefined,
);
const resetEffects = computed<string[]>(() =>
  preset.value
    ? presetChanges(props.row, preset.value).map((field): string =>
        t(`dashboard.commands.editor.resetFields.${field}`),
      )
    : [],
);

async function reset(): Promise<void> {
  resetOpen.value = false;
  failure.value = null;

  try {
    await resetToPreset.mutateAsync({ commandName: props.row.name });
    await nextTick();
    discard();
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

// The bot refuses to delete a command that a reward, timer, event response or the like still runs. That list is
// read first: it is shown here, and the confirm opens only when nothing is left to move or remove.
async function askDelete(): Promise<void> {
  failure.value = null;

  try {
    const lines = blastLines(
      await fetchCommandBlastRadius(channelId.value as string, props.row.name),
      t,
      te,
    );

    if (lines.length > 0) {
      failure.value = t('dashboard.commands.editor.inUse', { list: lines.join(' · ') });

      return;
    }

    confirmOpen.value = true;
  } catch (error) {
    failure.value = errorText(error, t);
  }
}

// A command saves a pipeline id only, so the shared reaction field binds through it: a pipeline pick sets the
// id, clearing it empties the id.
const reaction = computed<PickedTarget | null>({
  get: () =>
    draft.value.pipelineId === ''
      ? null
      : { kind: 'pipeline' as const, id: draft.value.pipelineId },
  set: (picked: PickedTarget | null): void => {
    if (picked === null) {
      draft.value.pipelineId = '';

      return;
    }

    if (picked.kind === 'pipeline') {
      draft.value.pipelineId = picked.id;
    }
  },
});

// The copy has the saved settings of this command, starts switched off, and takes no aliases: an alias belongs
// to one command, so the copy would be refused for the same one.
async function duplicate(): Promise<void> {
  const copyName = `${props.row.name}-copy`;

  failure.value = null;

  try {
    await create.mutateAsync({
      name: copyName,
      tier: props.row.tier,
      minPermissionLevel: props.row.minPermissionLevel,
      prefixMode: props.row.prefixMode,
      customPrefix: props.row.customPrefix,
      matchMode: props.row.matchMode,
      matchPattern: props.row.matchPattern,
      templateResponse: props.row.templateResponse,
      templateResponses: props.row.templateResponses,
      pipelineId: props.row.pipelineId,
      codeScriptId: props.row.codeScriptId,
      cooldownSeconds: props.row.cooldownSeconds,
      userCooldownSeconds: props.row.userCooldownSeconds,
      description: props.row.description,
      isEnabled: false,
      speakWithTts: props.row.speakWithTts,
      replyKind: props.row.replyKind,
    });
  } catch (error) {
    failure.value = errorText(error, t);

    return;
  }

  emit('duplicated', copyName);
}

function remove(): void {
  confirmOpen.value = false;
  emit('remove', props.row.name);
}
</script>

<template>
  <PanelCard data-command-editor tier="lead" pad :title="`!${row.name}`">
    <template #actions>
      <LabeledSwitch
        :label="$t('dashboard.commands.editor.enabled')"
        :help="$t('dashboard.commands.editor.enabledHelp')"
        :model-value="row.isEnabled"
        @update:model-value="toggle.mutate({ commandName: row.name, isEnabled: $event })"
      />
      <DetailClose />
    </template>
    <!-- One column that may shrink to 0: a plain grid column grows to its widest child, which pushed the role
         select and the pipeline button past the right edge of a phone. -->
    <div data-command-form class="grid grid-cols-[minmax(0,1fr)] gap-5">
      <!-- Who may trigger it comes first: it decides whether the reaction below ever runs. -->
      <Field class="md:max-w-sm">
        <FieldLabel>{{ $t("dashboard.commands.editor.role") }}</FieldLabel>
        <Select v-model="draft.minPermissionLevel">
          <SelectTrigger :aria-label="$t('dashboard.commands.editor.role')" class="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem v-for="level in rungNames" :key="level" :value="level">
              {{ $t(`dashboard.commands.roles.${level}`) }}
            </SelectItem>
          </SelectContent>
        </Select>
      </Field>

      <ReplyModeField
        v-model:mode="draft.mode"
        v-model:target="reaction"
        v-model:simple-kind="replyType"
        :simple-options="replyTypes"
        :new-pipeline-name="`!${row.name}`"
        pipeline-only
      >
        <!-- Text and Random reply share one grid cell; the hidden one still holds its height, so the
             switch between them never moves what sits below. -->
        <CodeScriptPicker v-if="scripted" v-model="draft.codeScriptId" />
        <div v-else class="grid *:[grid-area:1/1]">
          <TemplateField
            v-model="draft.templateResponse"
            context="command"
            :class="random ? 'invisible' : ''"
            :inert="random"
            :maxlength="500"
            :label="$t('dashboard.commands.editor.reply')"
            :placeholder="$t('dashboard.commands.editor.replyPlaceholder')"
          />
          <Field v-if="random" data-random-summary class="content-start">
            <FieldLabel>{{ $t("dashboard.commands.editor.randomPanel") }}</FieldLabel>
            <div class="flex items-center gap-3">
              <span class="text-sm text-muted-foreground">{{
                $t("dashboard.commands.editor.replyCount", { count: replyCount })
              }}</span>
              <Button type="button" variant="outline" size="sm" @click="repliesOpen = true">
                {{ $t("dashboard.commands.editor.editReplies") }}
              </Button>
            </div>
          </Field>
        </div>
        <!-- Where the reply goes belongs to a text reply; a pipeline or a script sends through its own step. -->
        <ReplyDeliveryField v-if="!scripted" v-model="draft.replyDelivery" />
        <!-- Speech belongs to a text reply; a pipeline or a script speaks through its own step. -->
        <LabeledSwitch
          v-if="!scripted"
          v-model="draft.speakWithTts"
          :label="$t('dashboard.commands.editor.speak')"
          :help="$t('dashboard.commands.editor.speakHelp')"
        />
      </ReplyModeField>

      <!-- Chat can hide fun replies and keep the need-to-know ones; the streamer says which this command is. -->
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel>{{ $t("dashboard.commands.editor.botReplyKind") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.commands.editor.botReplyKindHelp") }}</FieldInfo>
        </div>
        <SegmentedControl
          v-model="draft.botReplyKind"
          :label="$t('dashboard.commands.editor.botReplyKind')"
          :options="botReplyKindOptions"
        />
      </Field>

      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="command-aliases">{{ $t("dashboard.commands.editor.aliases") }}</FieldLabel>
          <FieldInfo>{{ $t("dashboard.commands.editor.aliasesHelp") }}</FieldInfo>
        </div>
        <Input
          id="command-aliases"
          v-model="draft.aliases"
          :aria-label="$t('dashboard.commands.editor.aliases')"
        />
      </Field>

      <Field>
        <FieldLabel for="command-description">{{
          $t("dashboard.commands.editor.description")
        }}</FieldLabel>
        <Input
          id="command-description"
          v-model="draft.description"
          :aria-label="$t('dashboard.commands.editor.description')"
        />
      </Field>

      <Collapsible class="rounded-lg border border-border">
        <CollapsibleTrigger
          data-limits-trigger
          class="group flex w-full items-center justify-between gap-3 rounded-lg px-3 py-2 text-left text-sm"
        >
          <span class="font-medium">{{ $t("dashboard.commands.editor.limits") }}</span>
          <span class="ml-auto truncate text-muted-foreground">{{ limitsSummary }}</span>
          <ChevronDown
            aria-hidden="true"
            class="size-4 shrink-0 text-muted-foreground transition-transform group-data-[state=open]:rotate-180"
          />
        </CollapsibleTrigger>
        <CollapsibleContent
          force-mount
          class="grid gap-4 border-t border-border p-3 data-[state=closed]:hidden"
        >
          <TriggerFields
            v-model:prefix-mode="draft.prefixMode"
            v-model:custom-prefix="draft.customPrefix"
            v-model:match-mode="draft.matchMode"
            v-model:match-pattern="draft.matchPattern"
          />
          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="command-chat-cooldown">{{
                $t("dashboard.commands.editor.chatCooldown")
              }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.commands.editor.chatCooldownHelp") }}</FieldInfo>
            </div>
            <Input
              id="command-chat-cooldown"
              type="number"
              min="0"
              step="1"
              :aria-label="$t('dashboard.commands.editor.chatCooldown')"
              :model-value="draft.cooldownSeconds"
              @update:model-value="setNumber('cooldownSeconds', $event)"
            />
          </Field>
          <Field>
            <div class="flex items-center gap-1.5">
              <FieldLabel for="command-person-cooldown">{{
                $t("dashboard.commands.editor.personCooldown")
              }}</FieldLabel>
              <FieldInfo>{{ $t("dashboard.commands.editor.personCooldownHelp") }}</FieldInfo>
            </div>
            <Input
              id="command-person-cooldown"
              type="number"
              min="0"
              step="1"
              :aria-label="$t('dashboard.commands.editor.personCooldown')"
              :model-value="draft.userCooldownSeconds"
              @update:model-value="setNumber('userCooldownSeconds', $event)"
            />
          </Field>
        </CollapsibleContent>
      </Collapsible>

      <InlineNotice v-if="failure" tone="error" compact>{{ failure }}</InlineNotice>
    </div>
    <template #footer>
      <EditorFooter
        v-model:confirm-open="confirmOpen"
        :delete-label="$t('dashboard.commands.editor.delete')"
        :discard-label="$t('dashboard.commands.editor.discard')"
        :save-label="$t('dashboard.commands.editor.save')"
        :unsaved="unsaved"
        :can-save="dirtyCount > 0 && valid"
        :save-reason="dirtyCount > 0 ? $t('common.off.fixFields') : undefined"
        :saving="update.isPending.value"
        :confirm-title="$t('dashboard.commands.editor.confirmTitle', { name: row.name })"
        :confirm-description="$t('dashboard.commands.editor.confirmBody')"
        :confirm-action="$t('dashboard.commands.editor.confirmAction')"
        @ask-delete="askDelete"
        @confirm-delete="remove"
        @discard="discard"
        @save="save"
      >
        <template #extra>
          <Button type="button"
                  variant="outline"
                  size="sm"
                  data-command-duplicate
                  :disabled="create.isPending.value"
                  @click="duplicate"
          >
            <Copy aria-hidden="true" />
            {{ $t("dashboard.commands.editor.duplicate") }}
          </Button>
          <PipelineDryRunButton
            v-if="row.pipelineId"
            :pipeline-id="row.pipelineId"
            :name="row.name"
          />
          <Button
            v-if="row.presetKey"
            type="button"
            variant="outline"
            size="sm"
            :disabled="resetToPreset.isPending.value"
            @click="resetOpen = true"
          >
            <RotateLeft aria-hidden="true" />
            {{ $t("dashboard.commands.editor.reset") }}
          </Button>
        </template>
      </EditorFooter>
    </template>
    <ConfirmDialog
      v-model:open="resetOpen"
      :title="$t('dashboard.commands.editor.resetTitle', { name: row.name })"
      :description="
        preset && resetEffects.length === 0
          ? $t('dashboard.commands.editor.resetSame')
          : $t('dashboard.commands.editor.resetBody')
      "
      :consequences="resetEffects"
      :action="$t('dashboard.commands.editor.resetAction')"
      @confirm="reset"
    />
  </PanelCard>
  <RandomReplyDialog v-model:open="repliesOpen" v-model="draft.replies" :sets="sets" />
</template>
