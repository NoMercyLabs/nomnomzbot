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
// The step form in the inspector: one row per setting, with the control its kind needs. Action settings come
// from the bot's catalog; block settings mirror the engine's block configs (PipelineTreeTypes.cs).
import {
  PARENT_PICKS,
  PICKER_KINDS,
  type PickerKind,
  type PipelineActionDescriptor,
  type PipelineActionField,
  type PipelineStep,
} from '@/api/pipelines';
import type { TextOf } from '@/composables/useLocalizedText';
import { lookup } from '@/lib/array';

import { pathShares } from './stepTree';
import {
  fieldHelp,
  fieldLabel,
  isEmpty,
  optionLabel,
  type Words,
} from './stepWords';

// line and lines are text, choice is a fixed list, choices is any number from a fixed list, pick searches what
// the bot lists for the kind, list is a setting with many items, map is names with values; fixed shows the value
// and is not edited here.
export type FieldControl =
  | 'line' |
  'lines' |
  'number' |
  'switch' |
  'choice' |
  'choices' |
  'pick' |
  'list' |
  'map' |
  'tts_segments' |
  'fixed';

export type FieldChoice = { value: string; label: string };

export type FieldRow = {
  name: string;
  label: string;
  // The bot's field kind; a pick asks the bot for this kind's options.
  kind: string;
  control: FieldControl;
  value: JsonValue | undefined;
  help: string;
  choices: FieldChoice[];
  required: boolean;
  templated: boolean;
  // The most items a list takes; unset means no limit.
  maxItems?: number;
  // Where the bot puts the field (placement, more); unset means in the list, in order.
  group?: string;
  // What an empty field means, shown inside it.
  placeholder?: string;
  // Where the value lives: an action setting, a block setting, or a setting of the step itself.
  target: 'action' | 'block_config' | 'step';
  // A locked control keeps its value but cannot be changed; the help says why.
  disabled?: boolean;
  // Variables the field offers by their plain name; the saved value keeps the token.
  tokens?: FieldToken[];
};

export type FieldToken = { token: string; label: string };

const page = 'dashboard.pipelines.workbench';

// The comparisons a switch case runs (PipelineEngine MatchesCase).
const CASE_OPERATORS = ['eq', 'ne', 'gt', 'lt', 'gte', 'lte', 'contains'] as const satisfies string[];
const LOOP_MODES = ['repeat', 'foreach', 'while'] as const satisfies string[];

export function isPickerKind(kind: string): kind is PickerKind {
  return (PICKER_KINDS as readonly string[]).includes(kind);
}

function controlOf(field: PipelineActionField): FieldControl {
  if (field.kind === 'key_value_map')
    return 'map';

  // A list of fixed values is picked, never typed: one typo would break the step.
  if (field.repeatable && field.kind === 'enum')
    return 'choices';

  if (field.repeatable)
    return 'list';

  if (field.kind === 'boolean')
    return 'switch';

  if (field.kind === 'number')
    return 'number';

  if (field.kind === 'enum')
    return 'choice';

  if (isPickerKind(field.kind))
    return 'pick';

  return field.templated
    ? 'lines'
    : 'line';
}

// A list item is text, unless it is a whole JSON object (an OBS request is one): then it saves as that object.
// Text with braces such as {user} is not valid JSON, so it stays text.
export function listItem(text: string): JsonValue {
  if (!text.trim().startsWith('{'))
    return text;

  try {
    const parsed: JsonValue = JSON.parse(text);

    return typeof parsed === 'object' && parsed !== null && !Array.isArray(parsed)
      ? parsed
      : text;
  } catch {
    return text;
  }
}

// A setting's value as text to compare, with no value as its own word.
export function jsonOf(value: JsonValue | undefined): string {
  return JSON.stringify(value) ?? 'none';
}

export function itemText(item: JsonValue | undefined): string {
  return typeof item === 'object' && item !== null
    ? JSON.stringify(item, null, 2)
    : String(item ?? '');
}

function narrows(row: FieldRow): boolean {
  if (row.control === 'choice')
    return true;

  return row.control === 'pick' && (PARENT_PICKS as readonly string[]).includes(row.kind);
}

// The step's closed choices that are set (provider = youtube) and its saved parent picks (scene = Gameplay):
// what a picker's list can narrow by.
export function choiceContext(rows: FieldRow[]): Record<string, string> {
  const set = rows.filter((row) =>
    narrows(row) && typeof row.value === 'string' && row.value !== '');

  return Object.fromEntries(set.map((row) =>
    [row.name, String(row.value)]));
}

// The settings one edit writes. A list the bot narrows by a closed choice (the playlist of one service) is
// cleared when that choice changes, so the step never keeps a pick the new choice does not list.
export function settingsAfter(
  rows: FieldRow[],
  edited: FieldRow,
  value: JsonValue | undefined,
): Record<string, JsonValue | undefined> {
  const written: Record<string, JsonValue | undefined> = { [edited.name]: value };

  if (edited.control !== 'choice' || value === edited.value)
    return written;

  for (const row of rows) {
    if (row.control === 'pick' && row.target === edited.target && row.value !== undefined) {
      written[row.name] = undefined;
    }
  }

  return written;
}

export function actionRows(
  step: PipelineStep,
  descriptor: PipelineActionDescriptor | undefined,
  words: Words & { text: TextOf },
): FieldRow[] {
  return settingRows(step.action.type, step.action, descriptor, words);
}

// The switches the bot reads as on while a step stores nothing for them, one per action type. Shown only:
// nothing is written until the switch is used.
const onUntilStored = {
  obs_filter: 'enabled',
  obs_input_mute: 'muted',
  run_pipeline: 'wait',
  vts_set_expression: 'active',
} as const satisfies Record<string, string>;

// The same form for an action that is not a step: a binding target runs one action with its settings.
export function settingRows(
  type: string,
  settings: Record<string, JsonValue | undefined>,
  descriptor: PipelineActionDescriptor | undefined,
  words: Words & { text: TextOf },
): FieldRow[] {
  return (descriptor?.fields ?? []).map((field) => {
    const control = type === 'play_tts' && field.name === 'segments'
      ? 'tts_segments'
      : controlOf(field);
    const saved = settings[field.name];

    return {
      name: field.name,
      label: fieldLabel(field.name, words),
      kind: field.kind,
      control,
      value: control === 'switch'
        ? (saved ?? lookup(onUntilStored, type) === field.name) === true
        : saved,
      help: fieldHelp(type, field, words.text),
      choices: (field.options ?? []).map((option) =>
        ({ value: option, label: optionLabel(option, words) })),
      required: field.required,
      templated: field.templated,
      maxItems: field.maxItems == null
        ? undefined
        : Number(field.maxItems),
      group: field.group ?? undefined,
      placeholder: field.placeholder
        ? words.text(field.placeholder, '')
        : undefined,
      target: 'action',
      tokens: tokensOf(type, field.name, words),
    };
  });
}

// What a read-aloud line takes from the viewer: {input} is the text they typed on the redemption.
function tokensOf(type: string, name: string, words: Words): FieldToken[] | undefined {
  if (type !== 'play_tts' || name !== 'text')
    return undefined;

  return [{ token: '{input}', label: words.t(`${page}.inspector.token.input`) }];
}

type BlockField = {
  name: string;
  control: FieldControl;
  choices?: readonly string[];
  fallback?: JsonValue | undefined;
};

function loopFields(mode: string): BlockField[] {
  const measure: BlockField[] = mode === 'foreach'
    ? [{ name: 'list_var', control: 'line' }]
    : [];
  const count: BlockField[] = mode === 'repeat'
    ? [{ name: 'count', control: 'number' }]
    : [];

  return [
    {
      name: 'mode',
      control: 'choice',
      choices: LOOP_MODES,
      fallback: 'repeat',
    },
    ...count,
    ...measure,
    { name: 'max_iterations', control: 'number' },
    { name: 'max_loop_runtime_seconds', control: 'number' },
  ];
}

function blockFields(step: PipelineStep): BlockField[] {
  const config = step.block_config ?? {};

  switch (step.block_kind) {
    case 'switch':
      return [{ name: 'value', control: 'lines' }];
    case 'switch_case':
      return [
        { name: 'match', control: 'line' },
        {
          name: 'operator',
          control: 'choice',
          choices: CASE_OPERATORS,
          fallback: 'eq',
        },
        {
          name: 'is_default',
          control: 'switch',
          fallback: false,
        },
      ];
    case 'loop':
      return loopFields(String(config.mode ?? 'repeat'));
    case 'random_case':
      return [{ name: 'weight', control: 'number' }];
    default:
      return [];
  }
}

// The words of one choice: a case compares like a condition, a repeat names its mode.
function choiceLabel(name: string, value: string, { t }: Words): string {
  return name === 'operator'
    ? t(`${page}.operator.${value}`)
    : t(`${page}.blockField.${name}.${value}`);
}

// The share of the picks the path at this position gets, in whole percents; the shares of all paths of the
// random branch add up to 100 (the same shares the card shows). No weight to share means no chance.
export function chancePercent(siblingWeights: number[], position: number): number {
  return pathShares(siblingWeights)[position] ?? 0;
}

// The first path with the step's weight, for a caller that does not know the position.
function positionOf(step: PipelineStep, siblingWeights: number[]): number {
  return siblingWeights.indexOf(Number(step.block_config?.weight ?? 1));
}

function weightHelp(
  step: PipelineStep,
  siblingWeights: number[],
  position: number | undefined,
  { t }: Words,
): string {
  const help = t(`${page}.blockField.weight.help`);

  if (siblingWeights.length === 0)
    return help;

  const percent = chancePercent(siblingWeights, position ?? positionOf(step, siblingWeights));

  return `${t(`${page}.blockField.weight.chance`, { percent })} ${help}`;
}

// A path of a random block gets its share as a percent in the help; its place among the paths (position) makes
// the shares add up to 100 when paths have the same weight.
export function blockRows(
  step: PipelineStep,
  words: Words,
  siblingWeights: number[] = [],
  position?: number,
): FieldRow[] {
  const config = step.block_config ?? {};

  return blockFields(step).map((field) =>
    ({
      name: field.name,
      label: words.t(`${page}.blockField.${field.name}.label`),
      kind: 'block',
      control: field.control,
      value: config[field.name] ?? field.fallback,
      help: field.name === 'weight'
        ? weightHelp(step, siblingWeights, position, words)
        : words.t(`${page}.blockField.${field.name}.help`),
      choices: (field.choices ?? []).map((value) =>
        ({ value, label: choiceLabel(field.name, value, words) })),
      required: false,
      templated: field.name === 'value',
      target: 'block_config',
    }));
}

export type StepProblem = { field: string; message: string };

// The bot may bound a number field; the catalog type does not name the bounds yet, so they are read when sent.
type BoundedField = PipelineActionField & {
  min?: number | string | null;
  max?: number | string | null;
};

function bound(value: number | string | null | undefined): number | undefined {
  return value === undefined || value === null || Number.isNaN(Number(value))
    ? undefined
    : Number(value);
}

function fixKey(field: PipelineActionField): 'pick' | 'choose' | 'enter' {
  if (isPickerKind(field.kind))
    return 'pick';

  return field.kind === 'enum'
    ? 'choose'
    : 'enter';
}

function rangeProblem(
  field: BoundedField,
  saved: JsonValue | undefined,
  words: Words,
): string | null {
  const named = { field: fieldLabel(field.name, words) };
  const min = bound(field.min);
  const max = bound(field.max);

  if (field.kind !== 'number' || typeof saved === 'object')
    return null;

  if (min !== undefined && Number(saved) < min)
    return words.t(`${page}.problem.min`, { ...named, min });

  return max !== undefined && Number(saved) > max
    ? words.t(`${page}.problem.max`, { ...named, max })
    : null;
}

function problemOf(field: BoundedField, saved: JsonValue | undefined, words: Words): string | null {
  const named = { field: fieldLabel(field.name, words) };

  if (isEmpty(saved)) {
    return field.required
      ? words.t(`${page}.problem.required.${fixKey(field)}`, named)
      : null;
  }

  const items = Array.isArray(saved)
    ? saved
    : [saved];
  const options = field.options ?? [];

  if (field.kind === 'enum' && options.length > 0 && items.some((item) => !options.includes(String(item))))
    return words.t(`${page}.problem.choice`, named);

  return rangeProblem(field, saved, words);
}

// What is wrong with a step's settings, one entry per field, each with how to fix it. A valid step has none.
export function stepProblems(
  step: PipelineStep,
  descriptor: PipelineActionDescriptor | undefined,
  words: Words,
): StepProblem[] {
  return (descriptor?.fields ?? []).flatMap((field) => {
    const message = problemOf(field, step.action[field.name], words);

    return message === null
      ? []
      : [{ field: field.name, message }];
  });
}
