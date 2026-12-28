<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A check without code: each rule picks what to look at, then shows the named fields its kind needs
// (CONDITION_FIELDS), and the rules pass together ("all") or alone ("any").
import Add from '~icons/nnz/add';
import Cross from '~icons/nnz/cross';
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';

import type { CheckRule, PipelineCheckGroup } from '@/api/pipelines';
import { testRunRoles } from '@/api/vocabulary';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import NumberInput from '@/components/layout/NumberInput.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { Button } from '@/components/ui/button';
import { Checkbox } from '@/components/ui/checkbox';
import { Input } from '@/components/ui/input';
import { Field, FieldLabel } from '@/components/ui/field';
import { merge } from '@/lib/array';

import {
  CHANCE_SUBJECT,
  CHECK_MATCHES,
  CHECK_OPERATORS,
  CHECK_VALUES,
  CONDITION_FIELDS,
  fieldValue,
  ROLE_SUBJECT,
  ruleFor,
  subjectOf,
  withAddedRule,
  withField,
  withoutRule,
  withRule,
} from './checkRules';
import { subjectWords } from './stepWords';

const props = defineProps<{
  check: PipelineCheckGroup;
  variables: string[];
}>();

const emit = defineEmits<{
  change: [check: PipelineCheckGroup];
}>();

const { t, te } = useI18n();
const page = 'dashboard.pipelines.workbench.check';
const uid = useId();

const matchOptions = computed(() =>
  CHECK_MATCHES.map((match) =>
    ({ value: match, label: t(`${page}.match.${match}`) })));

const subjectOptions = computed(() => {
  // A saved rule may look at a value this step no longer lists; it stays pickable.
  const saved = props.check.rules
    .filter((rule) =>
      rule.type === 'comparison')
    .map(subjectOf);
  const offered = merge(CHECK_VALUES, props.variables, saved);
  const values = Array.from(new Set(offered));
  const named = values.map((value) =>
    ({ value, label: subjectWords(value, { t, te }) }));

  return merge(
    [{ value: ROLE_SUBJECT, label: t(`${page}.subject.user_role`) }],
    [{ value: CHANCE_SUBJECT, label: t(`${page}.subject.random`) }],
    named,
  );
});

// The ladder UserRoleCondition ranks, the same one a test run picks from.
const roleOptions = computed(() =>
  testRunRoles.map((role) =>
    ({ value: role, label: t(`codeEditor.testRun.roles.${role}`) })));

const operatorOptions = computed(() =>
  CHECK_OPERATORS.map((operator) =>
    ({ value: operator, label: t(`dashboard.pipelines.workbench.operator.${operator}`) })));

function setMatch(match: string): void {
  emit('change', { ...props.check, match: match === 'any'
    ? 'any'
    : 'all' });
}

function setRule(index: number, rule: CheckRule): void {
  emit('change', withRule(props.check, index, rule));
}

function setSubject(index: number, subject: string): void {
  setRule(index, ruleFor(subject));
}

function setField(
  index: number,
  rule: CheckRule,
  name: string,
  value: string | number | boolean,
): void {
  setRule(index, withField(rule, name, value));
}

function fieldId(index: number, name: string): string {
  return `${uid}-${index}-${name}`;
}
</script>

<template>
  <div data-check-editor class="flex flex-col gap-3">
    <div class="flex items-center gap-2 text-sm">
      <span>{{ $t("dashboard.pipelines.workbench.check.passWhen") }}</span>
      <OptionSelect
        data-check-match
        class="w-40"
        :options="matchOptions"
        :model-value="check.match"
        :aria-label="$t('dashboard.pipelines.workbench.check.passWhen')"
        @update:model-value="setMatch"
      />
    </div>
    <ul class="m-0 flex list-none flex-col gap-2 p-0">
      <li
        v-for="(rule, index) in check.rules"
        :key="index"
        data-check-rule
        class="flex items-end gap-2 rounded-xl border p-1.5"
      >
        <div class="flex min-w-0 flex-1 flex-wrap items-end gap-2">
          <div data-check-field="subject" class="flex min-w-40 flex-1 flex-col gap-1">
            <FieldLabel :for="fieldId(index, 'subject')" class="text-xs text-muted-foreground">
              {{ $t("dashboard.pipelines.workbench.check.subjectLabel") }}
            </FieldLabel>
            <OptionSelect
              :id="fieldId(index, 'subject')"
              data-check-subject
              :options="subjectOptions"
              :model-value="subjectOf(rule)"
              :aria-label="$t('dashboard.pipelines.workbench.check.subjectLabel')"
              @update:model-value="setSubject(index, $event)"
            />
          </div>
          <div
            v-for="field in CONDITION_FIELDS[rule.type]"
            :key="field.name"
            :data-check-field="field.name"
            class="flex gap-1"
            :class="field.input === 'toggle'
              ? 'min-w-40 items-center'
              : 'min-w-28 flex-col'"
          >
            <Checkbox
              v-if="field.input === 'toggle'"
              :id="fieldId(index, field.name)"
              data-check-negate
              :model-value="fieldValue(rule, field.name) === true"
              @update:model-value="setField(index, rule, field.name, $event === true)"
            />
            <FieldLabel
              :for="fieldId(index, field.name)"
              :class="field.input === 'toggle'
                ? 'text-sm'
                : 'text-xs text-muted-foreground'"
            >
              {{ $t(`dashboard.pipelines.workbench.check.${field.label}`) }}
            </FieldLabel>
            <OptionSelect
              v-if="field.input === 'select' && field.name === 'min_role'"
              :id="fieldId(index, field.name)"
              data-check-value
              :options="roleOptions"
              :model-value="String(fieldValue(rule, field.name))"
              :aria-label="$t('dashboard.pipelines.workbench.check.roleLabel')"
              @update:model-value="setField(index, rule, field.name, $event)"
            />
            <OptionSelect
              v-else-if="field.input === 'select'"
              :id="fieldId(index, field.name)"
              data-check-operator
              :options="operatorOptions"
              :model-value="String(fieldValue(rule, field.name))"
              :aria-label="$t('dashboard.pipelines.workbench.check.operatorLabel')"
              @update:model-value="setField(index, rule, field.name, $event)"
            />
            <Field v-else-if="field.input === 'percent'" class="w-24">
              <NumberInput
                :id="fieldId(index, field.name)"
                data-check-percent
                :min="1"
                :max="100"
                :model-value="Number(fieldValue(rule, field.name))"
                :aria-label="$t('dashboard.pipelines.workbench.check.percentLabel')"
                @update:model-value="setField(index, rule, field.name, $event)"
              />
            </Field>
            <Input
              v-else-if="field.input === 'text'"
              :id="fieldId(index, field.name)"
              data-check-text
              :model-value="String(fieldValue(rule, field.name))"
              :aria-label="$t('dashboard.pipelines.workbench.check.valueLabel')"
              @update:model-value="setField(index, rule, field.name, String($event))"
            />
          </div>
        </div>
        <Button
          data-check-remove
          type="button"
          variant="ghost"
          size="icon"
          :aria-label="$t('dashboard.pipelines.workbench.check.remove')"
          @click="emit('change', withoutRule(check, index))"
        >
          <Cross class="size-5" aria-hidden="true" />
        </Button>
      </li>
    </ul>
    <InlineNotice v-if="check.rules.length === 0" data-check-empty tone="warning">
      {{ $t("dashboard.pipelines.workbench.check.empty") }}
    </InlineNotice>
    <Button
      data-check-add
      type="button"
      variant="outline"
      size="sm"
      class="self-start"
      @click="emit('change', withAddedRule(check))"
    >
      <Add aria-hidden="true" />
      {{ $t("dashboard.pipelines.workbench.check.add") }}
    </Button>
  </div>
</template>
