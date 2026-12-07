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

import type { EditorVariables, TestTrigger } from '@/composables/useEditorBridge';
import { merge } from '@/lib/array';

/** The sample whose typed words become its arguments, the way chat splits them. */
export const COMMAND_TRIGGER = 'command';

export type TestEventField = {
  name: string;
  kind: 'text' | 'number' | 'switch';
  // The sample's own value, shown until the person changes it.
  value: string;
};

// The places one viewer's name sits in. They hold one person, so they change together.
const VIEWER = ['user', 'user.name', 'viewer.name', 'target', 'target.name', 'target.displayname'];
// The same number under an older and a newer name.
const SAME_VALUE = [
  ['engagement.streak', 'streak.months'],
  ['streak.record', 'record'],
];
// The role picker and the words field set these.
const OWN_FIELD = ['user.role', 'also_said', 'args', 'args.count'];
const COMMAND_OWN_FIELD = ['message', 'target'];

const NUMBER = /^\d+(\.\d+)?$/;
const SWITCH = /^(true|false)$/i;
const TECHNICAL = /(^|[._])(id|provider|type|state|followed_at)$|_id$|uuid$/i;

function isTechnical(name: string): boolean {
  return TECHNICAL.test(name);
}

function kindOf(name: string, value: string): TestEventField['kind'] {
  if (isTechnical(name))
    return 'text';

  if (SWITCH.test(value))
    return 'switch';

  return NUMBER.test(value)
    ? 'number'
    : 'text';
}

// The values that follow `name` when it changes, itself included.
function linkedTo(variables: EditorVariables, name: string): string[] {
  if (name !== 'user')
    return SAME_VALUE.find(([first]) => first === name) ?? [name];

  const viewer = variables.user?.toLowerCase();

  return VIEWER.filter((key) => key === name || variables[key]?.toLowerCase() === viewer);
}

function rank(field: TestEventField): number {
  if (field.name === 'user')
    return 0;

  return isTechnical(field.name)
    ? 2
    : 1;
}

/**
 * The fields of a test event: the viewer first, the ids last. A value that follows another one has no field of its
 * own. `reads` are the values the code asks for; those the event does not have become empty text fields.
 */
export function testEventFields(
  trigger: TestTrigger | null,
  reads: readonly string[],
): TestEventField[] {
  const variables = trigger?.variables ?? {};
  const names = Object.keys(variables);
  const followers = names.flatMap((name) =>
    linkedTo(variables, name).filter((linked) => linked !== name));
  const ownField = trigger?.id === COMMAND_TRIGGER
    ? merge(OWN_FIELD, COMMAND_OWN_FIELD)
    : OWN_FIELD;
  const hidden = new Set(merge(followers, ownField));
  const own = names
    .filter((name) => !hidden.has(name))
    .map((name) => {
      const value = variables[name] ?? '';

      return {
        name,
        kind: kindOf(name, value),
        value,
      } as const satisfies TestEventField;
    });
  const extra = reads
    .filter((name) => !(name in variables) && !hidden.has(name) && !name.startsWith('args.'))
    .map((name) => ({
      name,
      kind: 'text',
      value: '',
    }) as const satisfies TestEventField);

  const fields = merge(own, extra).slice();

  return fields.sort((a, b) => rank(a) - rank(b));
}

/** Every value a change of one field sets, so the event never holds two names for one viewer. */
export function changedValues(
  trigger: TestTrigger | null,
  name: string,
  value: string,
): EditorVariables {
  const variables = trigger?.variables ?? {};
  const changed: EditorVariables = {};

  for (const key of linkedTo(variables, name)) {
    const before = variables[key];
    const isLogin = name === 'user' && key !== name && before === before?.toLowerCase();

    changed[key] = isLogin
      ? value.toLowerCase()
      : value;
  }

  const said = variables.also_said;
  const message = variables.message;

  if (name === 'message' && said && message) {
    changed.also_said = value
      ? said.split(message).join(value)
      : '';
  }

  return changed;
}
