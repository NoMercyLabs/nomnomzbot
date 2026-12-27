<!--
  -----------------------------------------------------------------------------
   Copyright (c) NoMercy Labs.

   This file is part of NomNomzBot. You may use, change and share it for free,
   for any noncommercial purpose, under the PolyForm Noncommercial License
   1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
   See LICENSE for details, and TRADEMARKS.md for the name and logo.

   SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
  -----------------------------------------------------------------------------
-->
<script setup lang="ts">
// A command definition's draft with the fields of the channel's built-in editor: the reply wording, who can use
// it, the two cooldowns and reading it aloud. The payload is the overrides blob a channel starts from, so a field
// the payload leaves out inherits the catalog default, shown on the field. Save keeps the whole payload as a new
// version and is the one primary action; Edit JSON is the raw fallback.
import { computed, ref, type ComputedRef, type Ref, type WritableComputedRef } from 'vue';
import { useI18n } from 'vue-i18n';

import { useBuiltinReplies, useBuiltins, type BuiltinReply } from '@/api/commands';
import { rungNames } from '@/api/permissions';
import DurationInput from '@/components/layout/DurationInput.vue';
import { formatClock } from '@/components/layout/formatCountdown';
import PanelCard from '@/components/layout/PanelCard.vue';
import { braced } from '@/components/layout/templatePlaceholders';
import TemplateField from '@/components/layout/TemplateField.vue';
import { Field, FieldLabel } from '@/components/ui/field';
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useLocalizedText } from '@/composables/useLocalizedText';
import { ensureWords } from '@/i18n';

import AdminCommandFieldHint from './AdminCommandFieldHint.vue';
import AdminPayloadDialog from './AdminPayloadDialog.vue';
import { commandWords, writeCommandPayload, type CommandPayload } from './commandPayload';
import { usePayloadDraft, type KeepPayload } from './usePayloadDraft';

const props = defineProps<{
  title: string;
  // The key of the definition: the built-in whose catalog defaults the fields show.
  commandKey: string;
  payload: CommandPayload;
  keep: KeepPayload;
}>();

const emit = defineEmits<{
  close: [];
  // Hands the draft over for the raw editor, with the payload that was kept last.
  editJson: [payloadJson: string, savedJson: string];
}>();

const { t } = useI18n();
const textOf = useLocalizedText();
const { channelId } = useCurrentChannel();
const builtins = useBuiltins(channelId);
const replyGroups = useBuiltinReplies(channelId);

const responses = ref<Record<string, string>>({ ...props.payload.responses });
const speak = ref(props.payload.speakWithTts);
const cooldown = ref(props.payload.cooldownSeconds);
const userCooldown = ref(props.payload.userCooldownSeconds);
const level = ref(props.payload.level);

const wordsReady = ref(false);

void ensureWords(commandWords).then(() => {
  wordsReady.value = true;
});

const builtin = computed(() =>
  builtins.data.value?.find((row) => row.builtinKey === props.commandKey));
const slots = computed<BuiltinReply[]>(
  () =>
    replyGroups.data.value?.find(
      (group) =>
        group.builtinKey === props.commandKey || group.commandKeys.includes(props.commandKey),
    )?.replies ?? [],
);

// The fields wait for the catalog, so a default nobody read yet never shows as a value. Once it was read, a later
// failed read does not take the fields away from someone who is typing.
const catalogState = computed(() => {
  if (builtins.data.value !== undefined && replyGroups.data.value !== undefined)
    return 'ready' as const;

  return builtins.isError.value || replyGroups.isError.value
    ? ('error' as const)
    : ('loading' as const);
});
const catalogError = computed(() => builtins.error.value ?? replyGroups.error.value);

function readCatalogAgain(): void {
  void builtins.refetch();
  void replyGroups.refetch();
}

// NaN when the key is no built-in command: there is no default, so the field stays empty.
const defaultCooldown = computed(() => Number(builtin.value?.defaultCooldownSeconds ?? Number.NaN));
const defaultUserCooldown = computed(() => Number(builtin.value?.defaultUserCooldownSeconds ?? Number.NaN));
const cooldownLength = lengthModel(cooldown, defaultCooldown);
const userCooldownLength = lengthModel(userCooldown, defaultUserCooldown);
const clock = (seconds: number): string | undefined =>
  Number.isNaN(seconds)
    ? undefined
    : formatClock(seconds);
const defaultLevel = computed(() => builtin.value?.defaultMinPermissionLevel);
const defaultRole = computed(() =>
  defaultLevel.value
    ? roleLabel(defaultLevel.value)
    : undefined);
const floor = computed<number>(() => Math.max(0, rungNames.indexOf(defaultLevel.value ?? '')));
const levels = computed<readonly string[]>(() => rungNames.slice(floor.value));
const roleLabel = (name: string): string => t(`dashboard.commands.roles.${name}`);

function hintOf(current: boolean, shown: string | undefined): string {
  if (shown === undefined)
    return t('dashboard.admin.content.commandEditor.noDefault');

  return current
    ? t('dashboard.commands.builtin.overrides', { value: shown })
    : t('dashboard.commands.builtin.default', { value: shown });
}

function slotLabel(slot: BuiltinReply): string {
  return textOf(slot.label, slot.slot);
}

function replyText(slot: BuiltinReply): string {
  return responses.value[slot.slot] ?? slot.defaultTemplate;
}

// A reply equal to the catalog wording is no override, so it leaves the payload.
function setReply(slot: BuiltinReply, text: string): void {
  if (text === slot.defaultTemplate) {
    backToDefaultReply(slot);
  } else {
    responses.value = { ...responses.value, [slot.slot]: text };
  }
}

function backToDefaultReply(slot: BuiltinReply): void {
  const kept = Object.entries(responses.value).filter(([name]) => name !== slot.slot);

  responses.value = Object.fromEntries(kept);
}

// The duration field shows the override, or the catalog default while there is none. A length equal to the
// default is no override; text that is not a length (NaN) leaves the override as it was. With no default an empty
// field is no override.
function lengthModel(
  override: Ref<number | null>,
  standard: ComputedRef<number>,
): WritableComputedRef<number> {
  return computed({
    get: () => override.value ?? standard.value,
    set: (value) => {
      const noDefault = Number.isNaN(standard.value);

      if (Number.isNaN(value) && !noDefault) return;

      override.value = Object.is(value, standard.value)
        ? null
        : value;
    },
  });
}

function currentJson(): string {
  return writeCommandPayload({
    responses: responses.value,
    speakWithTts: speak.value,
    cooldownSeconds: cooldown.value,
    userCooldownSeconds: userCooldown.value,
    level: level.value,
  });
}

const payloadDraft = usePayloadDraft({
  json: currentJson,
  keep: props.keep,
  blocked: () => catalogState.value !== 'ready',
});
</script>

<template>
  <AdminPayloadDialog
    data-command-payload-editor
    class="sm:max-w-xl"
    hook="command"
    :title="title"
    :description="$t('dashboard.admin.content.commandEditor.description')"
    :edit-json-text="$t('dashboard.admin.content.commandEditor.editJson')"
    :ready="wordsReady"
    :draft="payloadDraft"
    @edit-json="(payloadJson, savedJson) => emit('editJson', payloadJson, savedJson)"
    @close="emit('close')"
  >
      <PanelCard
        v-if="catalogState !== 'ready'"
        bare
        headless
        :title="title"
        :state="catalogState"
        :error-text="$t('dashboard.admin.content.commandEditor.defaultsFailed')"
        :error="catalogError"
        @retry="readCatalogAgain"
      />
      <div v-else class="flex flex-col gap-5">
        <Field v-for="slot in slots" :key="slot.slot">
          <TemplateField
            context="command"
            :maxlength="500"
            :label="slotLabel(slot)"
            :local-names="slot.variables.map((variable) => variable.name)"
            :model-value="replyText(slot)"
            @update:model-value="setReply(slot, $event)"
          />
          <p
            v-if="slot.variables.length > 0"
            class="flex flex-wrap gap-x-2 text-xs text-muted-foreground"
          >
            <span>{{ $t("dashboard.commands.builtin.variables") }}</span>
            <span
              v-for="variable in slot.variables"
              :key="variable.name"
              class="font-mono"
              :title="variable.description.text ?? ''"
            >{{ braced(variable.name) }}</span>
          </p>
          <AdminCommandFieldHint
            :hint="hintOf(slot.slot in responses, slot.defaultTemplate)"
            :field="slotLabel(slot)"
            :overridden="slot.slot in responses"
            @back="backToDefaultReply(slot)"
          />
        </Field>

        <Field>
          <FieldLabel>{{ $t("dashboard.commands.builtin.role") }}</FieldLabel>
          <Select v-model="level">
            <SelectTrigger :aria-label="$t('dashboard.commands.builtin.role')" class="w-full">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem v-for="name in levels" :key="name" :value="name">
                {{ roleLabel(name) }}
              </SelectItem>
            </SelectContent>
          </Select>
          <AdminCommandFieldHint
            :hint="hintOf(level !== null, defaultRole)"
            :field="$t('dashboard.commands.builtin.role')"
            :overridden="level !== null"
            @back="level = null"
          />
        </Field>

        <Field>
          <FieldLabel>{{ $t("dashboard.commands.builtin.globalCooldown") }}</FieldLabel>
          <DurationInput
            v-model="cooldownLength"
            data-command-cooldown
            optional
            :aria-label="$t('dashboard.commands.builtin.globalCooldown')"
          />
          <AdminCommandFieldHint
            :hint="hintOf(cooldown !== null, clock(defaultCooldown))"
            :field="$t('dashboard.commands.builtin.globalCooldown')"
            :overridden="cooldown !== null"
            @back="cooldown = null"
          />
        </Field>

        <Field>
          <FieldLabel>{{ $t("dashboard.commands.builtin.userCooldown") }}</FieldLabel>
          <DurationInput
            v-model="userCooldownLength"
            data-command-user-cooldown
            optional
            :aria-label="$t('dashboard.commands.builtin.userCooldown')"
          />
          <AdminCommandFieldHint
            :hint="hintOf(userCooldown !== null, clock(defaultUserCooldown))"
            :field="$t('dashboard.commands.builtin.userCooldown')"
            :overridden="userCooldown !== null"
            @back="userCooldown = null"
          />
        </Field>

        <Field>
          <div class="flex min-h-9 items-center justify-between gap-3">
            <FieldLabel>{{ $t("dashboard.commands.builtin.speak") }}</FieldLabel>
            <Switch v-model="speak" :aria-label="$t('dashboard.commands.builtin.speak')" />
          </div>
          <AdminCommandFieldHint
            :hint="hintOf(speak, t('dashboard.commands.builtin.off'))"
            :field="$t('dashboard.commands.builtin.speak')"
            :overridden="speak"
            @back="speak = false"
          />
        </Field>
      </div>
  </AdminPayloadDialog>
</template>
