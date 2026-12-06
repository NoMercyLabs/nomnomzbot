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

import type { ReplyMode } from '@/components/layout/replyMode';
import type { PickedTarget } from '@/lib/bindingTarget';
import { toUlid } from '@/lib/id';

// A responder answers with a text reply, a random reply, a code script or actions. Random reply and Code are
// stored as one action target of the responder: send_random_message with its lines, run_code with its script.
export type ReactionFlavor = 'simple' | 'random' | 'code' | 'full';

export const randomReplyAction = 'send_random_message';
export const codeScriptAction = 'run_code';

export function randomReplyTarget(messages: readonly string[]): PickedTarget {
  return {
    kind: 'action',
    id: '',
    actionType: randomReplyAction,
    params: { messages: [...messages] },
  };
}

export function codeScriptTarget(scriptId: string): PickedTarget {
  return {
    kind: 'action',
    id: '',
    actionType: codeScriptAction,
    params: { code_script_id: scriptId },
  };
}

export function flavorOf(mode: ReplyMode, target: PickedTarget | null): ReactionFlavor {
  if (mode === 'simple')
    return 'simple';

  if (target?.kind !== 'action')
    return 'full';

  if (target.actionType === randomReplyAction)
    return 'random';

  return target.actionType === codeScriptAction
    ? 'code'
    : 'full';
}

// The lines of a random-reply target; anything that is not a list of text is no line.
export function repliesOf(target: PickedTarget | null): string[] {
  const lines = target?.params?.messages;

  return Array.isArray(lines)
    ? lines.filter((line): line is string => typeof line === 'string')
    : [];
}

// The reason an Actions reaction cannot be saved yet, as a translation key: a Random reply with no line or a Code
// choice with no script would save an action that fails every time it runs. Null when it can be saved.
export function emptyReaction(mode: ReplyMode, target: PickedTarget | null): string | null {
  const flavor = flavorOf(mode, target);

  if (flavor === 'random' && repliesOf(target).every((line): boolean => line.trim() === ''))
    return 'common.replyMode.repliesRequired';

  if (flavor === 'code' && scriptIdOf(target) === '')
    return 'common.replyMode.scriptRequired';

  return null;
}

export function scriptIdOf(target: PickedTarget | null): string {
  const id = target?.params?.code_script_id;

  return typeof id === 'string'
    ? toUlid(id)
    : '';
}
