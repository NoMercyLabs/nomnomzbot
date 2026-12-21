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

import { describe, expect, it } from 'vitest';

import type { PipelineCondition, PipelineStep } from '@/api/pipelines';

import {
  copySteps,
  duplicateStep,
  insertSteps,
  laneEnd,
  numberLanes,
  pasteSteps,
  patchStep,
  removeStep,
  withIds,
} from '../components/stepEdits';

function step(over: Partial<PipelineStep>): PipelineStep {
  return {
    id: null,
    parent_step_id: null,
    branch: null,
    block_kind: null,
    block_config: null,
    order: 0,
    action: { type: 'send_message', message: 'hi' },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
    ...over,
  };
}

// 1 say, 2 if (yes: 2.1 inner), 3 wait.
const graph: PipelineStep[] = [
  step({ id: 'say' }),
  step({
    id: 'check',
    order: 1,
    block_kind: 'if',
    action: { type: 'if' },
  }),
  step({
    id: 'inner',
    parent_step_id: 'check',
    branch: 'then',
  }),
  step({
    id: 'wait',
    order: 2,
    action: { type: 'wait', seconds: 3 },
  }),
];

function counter(): () => string {
  let next = 0;

  return () => {
    next += 1;

    return `new${next}`;
  };
}

const shape = (steps: PipelineStep[]): string[] =>
  steps.map((item) =>
    `${item.id}@${item.parent_step_id ?? '-'}:${item.order}`);

describe('the step edits', () => {
  it('gives every step the bot saved without an id one of its own, and keeps the rest', () => {
    const steps = withIds([step({}), step({ id: 'kept', order: 1 })], counter());

    expect(steps.map((item) => item.id)).toEqual(['new1', 'kept']);
  });

  it('numbers each lane in the order the engine runs it, the list position breaking a tie', () => {
    const steps = numberLanes([
      step({ id: 'a' }),
      step({ id: 'b' }),
      step({
        id: 'inner',
        parent_step_id: 'a',
        order: 5,
      }),
      step({ id: 'c' }),
    ]);

    expect(shape(steps)).toEqual(['a@-:0', 'b@-:1', 'inner@a:0', 'c@-:2']);

    const copied = duplicateStep(steps, 'a', counter());

    expect(shape(copied).slice(0, 4)).toEqual(['a@-:0', 'b@-:2', 'inner@a:0', 'c@-:3']);
  });

  it('removes a block with every step inside it and closes the gap in the order', () => {
    expect(shape(removeStep(graph, 'check'))).toEqual(['say@-:0', 'wait@-:1']);
  });

  it('duplicates a block with its inner steps right after it, under new ids', () => {
    const steps = duplicateStep(graph, 'check', counter());

    expect(shape(steps)).toEqual([
      'say@-:0',
      'check@-:1',
      'inner@check:0',
      'wait@-:3',
      'new1@-:2',
      'new2@new1:0',
    ]);

    expect(steps.find((item) =>
      item.id === 'new2')?.branch).toBe('then');
  });

  it('adds a new step with its inner steps at the end of the lane it is given', () => {
    const block = [
      step({ id: 'pick', block_kind: 'random_branch' }),
      step({
        id: 'path',
        parent_step_id: 'pick',
        block_kind: 'random_case',
      }),
    ];
    const steps = insertSteps(graph, block, laneEnd(graph, 'check', 'then'));

    expect(shape(steps).slice(4)).toEqual(['pick@check:1', 'path@pick:0']);
    expect(steps[4]?.branch).toBe('then');
  });

  it('adds a new step at a place inside a lane and moves the later steps down', () => {
    const steps = insertSteps(graph, [step({ id: 'new' })], {
      parentId: null,
      branch: null,
      order: 1,
    });

    expect(shape(steps)).toEqual(['say@-:0', 'check@-:2', 'inner@check:0', 'wait@-:3', 'new@-:1']);
  });

  it('sets one setting of a step and keeps its other settings and the other steps', () => {
    const steps = patchStep(graph, 'wait', { action: { seconds: 5 }, continue_on_error: true });

    expect(steps[3]).toEqual({
      ...graph[3],
      action: { type: 'wait', seconds: 5 },
      continue_on_error: true,
    });

    expect(steps.slice(0, 3)).toEqual(graph.slice(0, 3));
  });

  it('drops a setting that is cleared, so the step saves without it', () => {
    const steps = patchStep(graph, 'say', { action: { message: undefined } });

    expect(steps[0]?.action).toEqual({ type: 'send_message' });
  });

  it('sets a block setting in its config, starting one when the block had none', () => {
    const steps = patchStep(graph, 'check', { block_config: { count: 3 } });

    expect(steps[1]?.block_config).toEqual({ count: 3 });
    expect(steps[1]?.action).toEqual({ type: 'if' });
  });

  it('sets the check of a step, and clears it and its stop switch with null', () => {
    const check = {
      type: 'group',
      match: 'any',
      rules: [{ type: 'user_role', min_role: 'moderator' }],
    } as const satisfies PipelineCondition;

    const checked = patchStep(graph, 'check', { condition: check, stop_on_match: true });
    const cleared = patchStep(checked, 'check', { condition: null });

    expect(checked[1]?.condition).toEqual(check);
    expect(cleared[1]?.condition).toBeNull();
    expect(cleared[1]?.stop_on_match).toBe(false);
    expect(patchStep(checked, 'check', { continue_on_error: true })[1]?.condition).toEqual(check);
  });

  it('copies a block with the steps inside it, and nothing else', () => {
    const copied = copySteps(graph, 'check');

    expect(copied.map((item) => item.id)).toEqual(['check', 'inner']);
    expect(copied[1]?.parent_step_id).toBe('check');
  });

  it('pastes a copy into another pipeline under fresh ids with contiguous lanes', () => {
    const other = [
      step({ id: 'x' }),
      step({ id: 'y', order: 1 }),
    ];
    const pasted = pasteSteps(other, copySteps(graph, 'check'), {
      parentId: null,
      branch: null,
      order: 1,
    }, counter());
    const ids = pasted.map((item) => item.id);

    expect(new Set(ids).size).toBe(ids.length);
    expect(shape(pasted)).toEqual(['x@-:0', 'y@-:2', 'new1@-:1', 'new2@new1:0']);
    expect(pasted.find((item) => item.id === 'new2')?.branch).toBe('then');
  });

  it('pastes two copied steps as new steps with fresh ids, also when they carry no id', () => {
    const pasted = pasteSteps(
      [],
      [step({ id: null }), step({ id: null, order: 1 })],
      {
        parentId: null,
        branch: null,
        order: 0,
      },
      counter(),
    );

    expect(pasted.map((item) => item.id)).toEqual(['new1', 'new2']);
  });

  it('leaves the source and the copy as they were after a paste', () => {
    const copied = copySteps(graph, 'check');
    const before = JSON.stringify(graph);

    pasteSteps(graph, copied, laneEnd(graph, null, null), counter());

    expect(JSON.stringify(graph)).toBe(before);
    expect(copied.map((item) => item.id)).toEqual(['check', 'inner']);
  });

  it('leaves the saved list as it was', () => {
    removeStep(graph, 'say');
    duplicateStep(graph, 'wait', counter());
    insertSteps(graph, [step({ id: 'new' })], laneEnd(graph, null, null));
    patchStep(graph, 'wait', { action: { seconds: 9 }, block_config: { count: 1 } });

    expect(shape(graph)).toEqual(['say@-:0', 'check@-:1', 'inner@check:0', 'wait@-:2']);
  });
});
