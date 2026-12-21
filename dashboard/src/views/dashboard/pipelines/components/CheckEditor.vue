<!--
  Copyright (c) NoMercy Labs.

  This file is part of NomNomzBot. You may use, change and share it for free,
  for any noncommercial purpose, under the PolyForm Noncommercial License
  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
  See LICENSE for details, and TRADEMARKS.md for the name and logo.

  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
-->
<script setup lang="ts">
// A check without code: each rule is three choices (what to look at, how it compares, the value),
// and the rules pass together ("all") or alone ("any").
import Add from '~icons/nnz/add';
import Cross from '~icons/nnz/cross';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';

import type { CheckRule, PipelineCheckGroup } from '@/api/pipelines';
import { testRunRoles } from '@/api/vocabulary';
import InlineNotice from '@/components/layout/InlineNotice.vue';
import OptionSelect from '@/components/layout/OptionSelect.vue';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { merge } from '@/lib/array';

import {
  CHANCE_SUBJECT,
  CHECK_MATCHES,
  CHECK_OPERATORS,
  CHECK_VALUES,
  ROLE_SUBJECT,
  ruleFor,
  subjectOf,
  withAddedRule,
  withoutRule,
  withRule,
} from './checkRules';
import { subjectWords } from './stepWords';

type Comparison = Extract<CheckRule, { type: 'comparison' }>;

const props = defineProps<{
  check: PipelineCheckGroup;
  variables: string[];
}>();

const emit = defineEmits<{
  change: [check: PipelineCheckGroup];
}>();

const { t, te } = useI18n();
const page = 'dashboard.pipelines.workbench.check';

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

function setRole(index: number, role: string): void {
  setRule(index, { type: 'user_role', min_role: role });
}

function setPercent(index: number, percent: string | number): void {
  setRule(index, { type: 'random', percent: Number(percent) });
}

function setComparison(index: number, rule: Comparison, part: Partial<Comparison>): void {
  setRule(index, { ...rule, ...part });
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
        class="flex flex-wrap items-center gap-2 rounded-xl border p-2"
      >
        <OptionSelect
          data-check-subject
          class="min-w-40 flex-1"
          :options="subjectOptions"
          :model-value="subjectOf(rule)"
          :aria-label="$t('dashboard.pipelines.workbench.check.subjectLabel')"
          @update:model-value="setSubject(index, $event)"
        />
        <template v-if="rule.type === 'user_role'">
          <span class="text-sm">{{ $t("dashboard.pipelines.workbench.check.atLeast") }}</span>
          <OptionSelect
            data-check-value
            class="w-40"
            :options="roleOptions"
            :model-value="rule.min_role"
            :aria-label="$t('dashboard.pipelines.workbench.check.valueLabel')"
            @update:model-value="setRole(index, $event)"
          />
        </template>
        <template v-else-if="rule.type === 'random'">
          <Input
            data-check-percent
            class="w-20"
            type="number"
            min="1"
            max="100"
            :model-value="rule.percent"
            :aria-label="$t('dashboard.pipelines.workbench.check.percentLabel')"
            @update:model-value="setPercent(index, $event)"
          />
          <span class="text-sm">{{ $t("dashboard.pipelines.workbench.check.percent") }}</span>
        </template>
        <template v-else>
          <OptionSelect
            data-check-operator
            class="w-40"
            :options="operatorOptions"
            :model-value="rule.operator"
            :aria-label="$t('dashboard.pipelines.workbench.check.operatorLabel')"
            @update:model-value="setComparison(index, rule, { operator: $event })"
          />
          <Input
            data-check-text
            class="w-28"
            :model-value="rule.right"
            :aria-label="$t('dashboard.pipelines.workbench.check.valueLabel')"
            @update:model-value="setComparison(index, rule, { right: String($event) })"
          />
        </template>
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
