<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// The open earning rule beside the list: its switch, which saves at once, and the amount and pause, which are a
// draft that Save sends. The bot keeps one rule per source, so the source is the title and never changes.
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import { ruleChange, useSaveEarningRule, type EarningRule, type EarningRuleChange } from '@/api/economy';
import LabeledSwitch from '@/components/layout/LabeledSwitch.vue';
import { Field, FieldInfo, FieldLabel } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { useCan } from '@/composables/useCan';
import { useCurrentChannel } from '@/composables/useCurrentChannel';
import { useEditorForm } from '@/composables/useEditorForm';

import { numberOrNull, optionalNumber } from '../economyForms';
import ResourceEditor from '@/components/layout/ResourceEditor.vue';

const props = defineProps<{ rule: EarningRule }>();

defineEmits<{ remove: [] }>();

const { t } = useI18n();
const { can } = useCan();
const { channelId } = useCurrentChannel();
const save = useSaveEarningRule(channelId);

const title = computed<string>(() => t(`dashboard.economy.sources.${props.rule.source}`));

const send = (change: Partial<EarningRuleChange>): Promise<void> =>
  save.mutateAsync({ ...ruleChange(props.rule), ...change });

const { form, failure, dirtyCount, attempt, submit, discard } = useEditorForm({
  saved: () => ({
    rate: Number(props.rule.rate),
    pause: optionalNumber(props.rule.unitWindowSeconds),
  }),
  send: ({ rate, pause }) => send({ rate, unitWindowSeconds: numberOrNull(pause) }),
});
</script>

<template>
  <ResourceEditor
    data-rule-editor
    :title="title"
    :writable="can('economy:earning-rules:write')"
    :deletable="can('economy:earning-rules:delete')"
    :dirty-count="dirtyCount"
    :saving="save.isPending.value"
    :failure="failure"
    :confirm-title="$t('dashboard.economy.rules.confirmTitle')"
    :confirm-description="$t('dashboard.economy.rules.confirmBody')"
    :confirm-action="$t('dashboard.economy.rules.confirmAction')"
    @save="submit"
    @discard="discard"
    @remove="$emit('remove')"
  >
    <template #actions>
      <LabeledSwitch
        action="economy:earning-rules:write"
        :label="$t('resourceEditor.enabled')"
        :help="$t('resourceEditor.enabledHelp')"
        :model-value="rule.isEnabled"
        @update:model-value="attempt(() => send({ isEnabled: !rule.isEnabled }))"
      />
    </template>
    <div class="grid gap-4 md:grid-cols-2">
      <Field>
        <FieldLabel for="rule-edit-rate">{{ $t('dashboard.economy.rules.dialog.rate') }}</FieldLabel>
        <Input
          id="rule-edit-rate"
          v-model.number="form.rate"
          data-rule-rate
          type="number"
          min="0"
          step="1"
        />
      </Field>
      <Field>
        <div class="flex items-center gap-1.5">
          <FieldLabel for="rule-edit-window">{{ $t('dashboard.economy.rules.dialog.window') }}</FieldLabel>
          <FieldInfo>{{ $t('dashboard.economy.rules.dialog.windowHelp') }}</FieldInfo>
        </div>
        <Input
          id="rule-edit-window"
          v-model.number="form.pause"
          data-rule-window
          type="number"
          min="0"
          step="1"
        />
      </Field>
    </div>
  </ResourceEditor>
</template>
