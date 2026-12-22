// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

import type {
  CheckRule,
  PipelineCheckGroup,
  PipelineCondition,
  PipelineStep,
} from '@/api/pipelines';

// A check is one group of rules (PipelineCheckGroup.cs on the server); each rule is three choices.
export const ROLE_SUBJECT = 'user_role';

export const CHANCE_SUBJECT = 'random';

export const CHECK_MATCHES = ['all', 'any'] as const satisfies PipelineCheckGroup['match'][];

// The operators ComparisonCondition reads.
export const CHECK_OPERATORS = [
  'eq',
  'ne',
  'gt',
  'lt',
  'gte',
  'lte',
  'contains',
  'starts_with',
  'ends_with',
] as const satisfies string[];

// Run values a rule can compare besides earlier steps' variables.
export const CHECK_VALUES = ['stream.viewers', 'args.1'] as const satisfies string[];

type ConditionField = {
  name: string;
  input: 'select' | 'percent' | 'text' | 'toggle';
  label: string;
};

// What each condition kind asks for after its subject, in the order shown. `name` is the saved key,
// `input` the control, `label` the key under the check words.
export const CONDITION_FIELDS = {
  user_role: [
    {
      name: 'min_role',
      input: 'select',
      label: 'roleLabel',
    },
  ],
  random: [
    {
      name: 'percent',
      input: 'percent',
      label: 'percentLabel',
    },
  ],
  comparison: [
    {
      name: 'operator',
      input: 'select',
      label: 'operatorLabel',
    },
    {
      name: 'right',
      input: 'text',
      label: 'valueLabel',
    },
    {
      name: 'negate',
      input: 'toggle',
      label: 'negateLabel',
    },
  ],
} as const satisfies Record<CheckRule['type'], ConditionField[]>;

export function emptyCheck(): PipelineCheckGroup {
  return {
    type: 'group',
    match: 'all',
    rules: [],
  };
}

export function isCheckGroup(condition: PipelineCondition): condition is PipelineCheckGroup {
  return condition.type === 'group';
}

// The editor works on a group; an older step's single condition becomes its one rule.
export function checkOf(condition: PipelineCondition): PipelineCheckGroup {
  return isCheckGroup(condition)
    ? condition
    : {
        type: 'group',
        match: 'all',
        rules: [condition],
      };
}

export function hasRules(condition: PipelineCondition | null): boolean {
  return condition !== null && checkOf(condition).rules.length > 0;
}

function isEmptyCheck(step: PipelineStep): boolean {
  return step.condition !== null && !hasRules(step.condition);
}

// The card to jump to before a save: the server refuses a check with no rules (EMPTY_CHECK).
export function firstEmptyCheck(steps: PipelineStep[]): string | null {
  return steps.find(isEmptyCheck)?.id ?? null;
}

export function ruleFor(subject: string): CheckRule {
  if (subject === ROLE_SUBJECT)
    return { type: 'user_role', min_role: 'moderator' };

  if (subject === CHANCE_SUBJECT)
    return { type: 'random', percent: 50 };

  return {
    type: 'comparison',
    left: `{${subject}}`,
    operator: 'eq',
    right: '',
    negate: false,
  };
}

export function subjectOf(rule: CheckRule): string {
  switch (rule.type) {
    case 'user_role':
      return ROLE_SUBJECT;
    case 'random':
      return CHANCE_SUBJECT;
    default:
      return rule.left.replace(/^\{(.*)\}$/u, '$1');
  }
}

type FieldValue = string | number | boolean;

type ComparisonRule = Extract<CheckRule, { type: 'comparison' }>;

// The value a descriptor field holds in this rule, read by the field's saved name.
export function fieldValue(rule: CheckRule, name: string): FieldValue {
  switch (rule.type) {
    case 'user_role':
      return rule.min_role;
    case 'random':
      return rule.percent;
    default:
      return comparisonField(rule, name);
  }
}

function comparisonField(rule: ComparisonRule, name: string): FieldValue {
  switch (name) {
    case 'operator':
      return rule.operator;
    case 'right':
      return rule.right;
    default:
      return rule.negate;
  }
}

// The rule with one descriptor field set. The subject select is not a field: it can change the kind.
export function withField(rule: CheckRule, name: string, value: FieldValue) {
  switch (rule.type) {
    case 'user_role':
      return { ...rule, min_role: String(value) } as const satisfies CheckRule;
    case 'random':
      return { ...rule, percent: Number(value) } as const satisfies CheckRule;
    default:
      return withComparisonField(rule, name, value);
  }
}

function withComparisonField(rule: ComparisonRule, name: string, value: FieldValue) {
  switch (name) {
    case 'operator':
      return { ...rule, operator: String(value) } as const satisfies CheckRule;
    case 'right':
      return { ...rule, right: String(value) } as const satisfies CheckRule;
    case 'negate':
      return { ...rule, negate: value === true } as const satisfies CheckRule;
    default:
      return rule;
  }
}

export function withRule(check: PipelineCheckGroup, index: number, rule: CheckRule) {
  return {
    ...check,
    rules: check.rules.map((current, at) =>
      at === index
        ? rule
        : current),
  } as const satisfies PipelineCheckGroup;
}

export function withAddedRule(check: PipelineCheckGroup): PipelineCheckGroup {
  return {
    ...check,
    rules: [...check.rules, ruleFor(ROLE_SUBJECT)],
  };
}

export function withoutRule(check: PipelineCheckGroup, index: number) {
  return {
    ...check,
    rules: check.rules.filter((_rule, at) => at !== index),
  } as const satisfies PipelineCheckGroup;
}
