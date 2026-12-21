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

import type { JsonValue } from '@/lib/json';
// The words a step card and the inspector show. Action titles come from the KMP block names
// (pipelineBlock.<type>, copied by scripts/gen-schema-words.mjs); an action without one is humanized from its
// type, as the KMP editor does. Descriptions and field help are the bot's schema words.
import type {
  PipelineActionDescriptor,
  PipelineActionField,
  PipelineBlastRadius,
  CheckRule,
  PipelineCondition,
  PipelineStep,
} from '@/api/pipelines';
import type { TextOf } from '@/composables/useLocalizedText';
import { merge } from '@/lib/array';
import { humanize } from '@/lib/text';

import { checkOf, subjectOf } from './checkRules';
import type { StepLane } from './stepTree';

export type Words = {
  t: (key: string, named?: Record<string, string | number>) => string;
  te: (key: string) => boolean;
};

export type StartSource = { kind: 'command' | 'chat' | 'timer' | 'event'; name: string };

const page = 'dashboard.pipelines.workbench';

// The words of the step parts belong to the pipelines pages. A form on another page loads them with this
// (ensureWords); one shared loader, so a language switch reloads them once.
export const pipelineWords = (locale: string) => import(`../i18n/${locale}.json`);

export function actionTitle(type: string, { t, te }: Words): string {
  const key = `pipelineBlock.${type}`;

  return te(key)
    ? t(key)
    : humanize(type);
}

export function stepTitle(step: PipelineStep, words: Words): string {
  return step.block_kind === null
    ? actionTitle(step.action.type, words)
    : words.t(`${page}.block.${step.block_kind}`);
}

export function stepSentence(
  descriptor: PipelineActionDescriptor | undefined,
  text: TextOf,
): string {
  return descriptor
    ? text(descriptor.description, '')
    : '';
}

// A run value a rule looks at, in words ("viewers watching"); a variable keeps its own name.
export function subjectWords(value: string, { t, te }: Words): string {
  const key = `${page}.check.value.${value.replaceAll('.', '_')}`;

  return te(key)
    ? t(key)
    : value;
}

function comparisonWords(rule: Extract<CheckRule, { type: 'comparison' }>, words: Words): string {
  const subject = subjectOf(rule);
  const named = subjectWords(subject, words);
  const operatorKey = `${page}.operator.${rule.operator}`;
  const text = words.t(`${page}.check.rule.comparison`, {
    left: named === subject
      ? rule.left
      : named,
    right: rule.right,
    operator: words.te(operatorKey)
      ? words.t(operatorKey)
      : rule.operator,
  });

  return rule.negate
    ? words.t(`${page}.check.rule.not`, { rule: text })
    : text;
}

function roleWords(role: string, words: Words): string {
  return words.t(`${page}.check.rule.user_role`, { role: words.t(`codeEditor.testRun.roles.${role}`) });
}

function ruleWords(rule: CheckRule, words: Words): string {
  switch (rule.type) {
    case 'user_role':
      return roleWords(rule.min_role, words);
    case 'random':
      return words.t(`${page}.check.rule.random`, { percent: rule.percent });
    default:
      return comparisonWords(rule, words);
  }
}

export function conditionSentence(condition: PipelineCondition, words: Words): string {
  const check = checkOf(condition);

  if (check.rules.length === 0)
    return words.t(`${page}.check.noRules`);

  const joiner = words.t(`${page}.check.${check.match === 'any'
    ? 'or'
    : 'and'}`);
  const rules = check.rules.map((rule) =>
    ruleWords(rule, words));

  return words.t(`${page}.check.sentence`, { rules: rules.join(` ${joiner} `) });
}

export function isEmpty(value: JsonValue | undefined): boolean {
  if (Array.isArray(value))
    return value.length === 0;

  return value === undefined || value === null || String(value).trim() === '';
}

// A field's name as the KMP editor labels it (pipelineField.<name>), humanized when it has no label.
export function fieldLabel(name: string, { t, te }: Words): string {
  const key = `pipelineField.${name}`;

  return te(key)
    ? t(key)
    : humanize(name);
}

// A fixed choice's name (pipelineOption.<value>), humanized when it has no name.
export function optionLabel(value: string, { t, te }: Words): string {
  const key = `pipelineOption.${value}`;

  return te(key)
    ? t(key)
    : humanize(value);
}

// The required fields the step still leaves empty: the card says "Not set up yet" for them.
export function missingFields(
  step: PipelineStep,
  descriptor: PipelineActionDescriptor | undefined,
  words: Words,
): string[] {
  return (descriptor?.fields ?? [])
    .filter((field) =>
      field.required && isEmpty(step.action[field.name]))
    .map((field) =>
      fieldLabel(field.name, words));
}

// The first setting the step holds, as one line, so a card says which step it is (two Send message cards differ
// only by their message). A switch says nothing on its own, so it is skipped.
export function stepSetting(
  step: PipelineStep,
  descriptor: PipelineActionDescriptor | undefined,
  words: Words,
): string | null {
  for (const field of descriptor?.fields ?? []) {
    const saved = step.action[field.name];
    const value = typeof saved === 'boolean'
      ? null
      : valueText(saved);

    if (value !== null)
      return words.t(`${page}.setting`, { label: fieldLabel(field.name, words), value });
  }

  return null;
}

export function fieldHelp(type: string, field: PipelineActionField, text: TextOf): string {
  return text(field.description, '') || text({ key: `pipeline.${type}.${field.name}.help` }, '');
}

// A saved value as one line of text; an empty value is null so the inspector can say "Not set".
export function valueText(value: JsonValue | undefined): string | null {
  if (isEmpty(value))
    return null;

  if (Array.isArray(value))
    return value.map(String).join(', ');

  if (typeof value === 'object')
    return JSON.stringify(value);

  return String(value);
}

export function laneTitle(lane: StepLane, index: number, { t }: Words): string {
  if (lane.kind === 'case') {
    return lane.head?.block_config?.is_default === true
      ? t(`${page}.lane.otherwise`)
      : t(`${page}.lane.case`, { match: valueText(lane.head?.block_config?.match) ?? '' });
  }

  if (lane.kind === 'path')
    return t(`${page}.lane.path`, { letter: String.fromCharCode(65 + index) });

  return t(`${page}.lane.${lane.kind}`);
}

function sourcesOf(kind: StartSource['kind'], names: string[]): StartSource[] {
  return names.map((name) =>
    ({ kind, name }));
}

// Everything that starts this pipeline, from its blast radius.
export function startSources(radius: PipelineBlastRadius | undefined): StartSource[] {
  if (!radius)
    return [];

  const events = radius.eventResponseEventTypes.map(humanize);
  const sources = merge(
    sourcesOf('command', radius.commandNames),
    sourcesOf('chat', radius.chatTriggerPatterns),
    sourcesOf('timer', radius.timerNames),
    sourcesOf('event', events),
  );

  return [...sources];
}
