<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A new command: a name and what it does. The reaction is the same switch as in the command editor and every
// other responder: Text, Random reply, Code script, or Actions (a pipeline, built from the step palette).
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';

import { useCreateCommand, type NewCommand } from '@/api/commands';
import ReplyDeliveryField from '@/components/layout/ReplyDeliveryField.vue';
import ReplyModeField from '@/components/layout/ReplyModeField.vue';
import {
  deliveryToSave,
  plainDelivery,
  type ReplyDelivery,
  type ReplyMode,
} from '@/components/layout/replyMode';
import type { PickedTarget } from '@/lib/bindingTarget';
import FormDialog from '@/components/layout/FormDialog.vue';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { errorText, fieldErrorLines } from '@/lib/errors';

import type { MatchMode, PrefixMode } from './commandDraft';
import RandomReplyList from './RandomReplyList.vue';
import TriggerFields from './TriggerFields.vue';
import CodeScriptPicker from './CodeScriptPicker.vue';

type Kind = 'text' | 'random' | 'code' | 'pipeline';

const open = defineModel<boolean>('open', { required: true });
const emit = defineEmits<{ created: [name: string] }>();

const { t } = useI18n();
const { channelId } = useCurrentChannel();
const create = useCreateCommand(channelId);

const name = ref('');
const mode = ref<ReplyMode>('simple');
const replyType = ref('text');
const reply = ref('');
const replies = ref<string[]>(['']);
const pipelineId = ref('');
const codeScriptId = ref('');
const delivery = ref<ReplyDelivery>({ ...plainDelivery });
const prefixMode = ref<PrefixMode>('Default');
const customPrefix = ref('');
const matchMode = ref<MatchMode>('StartsWith');
const matchPattern = ref('');
const error = ref<string | undefined>(undefined);

watch(open, (isOpen: boolean): void => {
  if (!isOpen) return;

  name.value = '';
  mode.value = 'simple';
  replyType.value = 'text';
  reply.value = '';
  replies.value = [''];
  pipelineId.value = '';
  codeScriptId.value = '';
  delivery.value = { ...plainDelivery };
  prefixMode.value = 'Default';
  customPrefix.value = '';
  matchMode.value = 'StartsWith';
  matchPattern.value = '';
  error.value = undefined;
});

const replyTypes = computed(
  () =>
    [
      { value: 'text', label: t('dashboard.commands.editor.typeText') },
      { value: 'random', label: t('dashboard.commands.editor.typeRandomReply') },
      { value: 'code', label: t('dashboard.commands.editor.typeCode') },
    ] as const satisfies { value: string; label: string }[],
);
const simpleKinds = ['text', 'random', 'code'] as const satisfies Kind[];
const kind = computed<Kind>(() =>
  mode.value === 'full'
    ? 'pipeline'
    : (simpleKinds.find((item): boolean => item === replyType.value) ?? 'text'));
const replyLines = computed<string[]>(() => replies.value.filter((line): boolean => line.trim() !== ''));

// A command saves a pipeline id only, so the shared reaction field binds through it, as in the command editor.
const reaction = computed<PickedTarget | null>({
  get: () =>
    pipelineId.value === ''
      ? null
      : { kind: 'pipeline' as const, id: pipelineId.value },
  set: (picked: PickedTarget | null): void => {
    pipelineId.value = picked?.kind === 'pipeline'
      ? picked.id
      : '';
  },
});

// Where the reply goes belongs to a text reply; a pipeline or a script sends through its own step.
const textReply = computed<boolean>(() => kind.value === 'text' || kind.value === 'random');

const triggerOk = computed<boolean>(
  () =>
    (prefixMode.value !== 'Custom' || customPrefix.value !== '') &&
    (matchMode.value !== 'Regex' || matchPattern.value !== ''),
);

function cleaned(raw: string): string {
  return raw.trim().replace(/^!+/, '').toLowerCase();
}

// Only the trigger options that differ from the bot's defaults travel with the new command.
function triggerOf() {
  return {
    ...(prefixMode.value === 'Default'
      ? {}
      : { prefixMode: prefixMode.value }),
    ...(prefixMode.value === 'Custom'
      ? { customPrefix: customPrefix.value }
      : {}),
    ...(matchMode.value === 'StartsWith'
      ? {}
      : { matchMode: matchMode.value }),
    ...(matchMode.value === 'Regex'
      ? { matchPattern: matchPattern.value }
      : {}),
  } as const satisfies Partial<NewCommand>;
}

function replyOf(): Partial<NewCommand> {
  if (kind.value === 'random')
    return { tier: 'template', templateResponses: replyLines.value };

  if (kind.value === 'pipeline')
    return { tier: 'pipeline', pipelineId: pipelineId.value };

  if (kind.value === 'code')
    return { tier: 'code', codeScriptId: codeScriptId.value };

  return { tier: 'template', templateResponse: reply.value };
}

function bodyOf(clean: string) {
  return {
    name: clean,
    ...replyOf(),
    ...(textReply.value
      ? { replyDelivery: deliveryToSave(delivery.value) }
      : {}),
    ...triggerOf(),
  } as const satisfies NewCommand;
}

// A refusal speaks about the reaction it saw; another pick makes it stale.
watch(kind, (): void => {
  error.value = undefined;
});

// A reaction with nothing in it would save a command that fails every time chat runs it.
function missingReaction(): string | undefined {
  if (kind.value === 'random' && replyLines.value.length === 0)
    return t('dashboard.commands.dialog.repliesRequired');

  if (kind.value === 'code' && codeScriptId.value === '')
    return t('dashboard.commands.dialog.scriptRequired');

  if (kind.value === 'pipeline' && pipelineId.value === '')
    return t('dashboard.commands.dialog.actionsRequired');

  return undefined;
}

async function submit(): Promise<void> {
  const clean = cleaned(name.value);

  if (clean === '') {
    error.value = t('dashboard.commands.dialog.nameRequired');

    return;
  }

  if (!triggerOk.value) {
    error.value = t('dashboard.commands.dialog.triggerRequired');

    return;
  }

  const missing = missingReaction();

  if (missing) {
    error.value = missing;

    return;
  }

  error.value = undefined;

  try {
    await create.mutateAsync(bodyOf(clean));
  } catch (failure) {
    error.value = [errorText(failure, t), ...fieldErrorLines(failure)].join(' ');

    return;
  }

  open.value = false;
  emit('created', clean);
}
</script>

<template>
  <FormDialog
    v-model:open="open"
    :title="$t('dashboard.commands.dialog.title')"
    :description="$t('dashboard.commands.dialog.description')"
    :action="$t('dashboard.commands.dialog.create')"
    :pending="create.isPending.value"
    :error="error"
    @submit="submit"
  >
    <Field>
      <FieldLabel for="new-command-name">{{ $t('dashboard.commands.dialog.name') }}</FieldLabel>
      <Input
        id="new-command-name"
        v-model="name"
        data-new-name
        autocomplete="off"
        :placeholder="$t('dashboard.commands.dialog.namePlaceholder')"
      />
    </Field>
    <ReplyModeField
      v-model:mode="mode"
      v-model:target="reaction"
      v-model:simple-kind="replyType"
      :simple-options="replyTypes"
      :new-pipeline-name="`!${cleaned(name)}`"
      pipeline-only
    >
      <CodeScriptPicker v-if="kind === 'code'" v-model="codeScriptId" />
      <RandomReplyList v-else-if="kind === 'random'" v-model="replies" />
      <TemplateField
        v-else
        v-model="reply"
        context="command"
        :maxlength="500"
        :label="$t('dashboard.commands.editor.reply')"
      />
      <ReplyDeliveryField v-if="textReply" v-model="delivery" />
    </ReplyModeField>
    <TriggerFields
      v-model:prefix-mode="prefixMode"
      v-model:custom-prefix="customPrefix"
      v-model:match-mode="matchMode"
      v-model:match-pattern="matchPattern"
    />
  </FormDialog>
</template>
