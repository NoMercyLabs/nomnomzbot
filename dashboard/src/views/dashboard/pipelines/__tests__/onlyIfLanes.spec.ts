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
import { shallowRef } from 'vue';

import type { Pipeline, PipelineCondition, PipelineStep } from '@/api/pipelines';

import { canRemovePath, isOnlyIf, newPath, onlyIfLanes } from '../components/onlyIfLanes';
import { insertSteps, laneEnd } from '../components/stepEdits';
import { useStepDraft } from '../useStepDraft';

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

const modsOnly = {
  type: 'user_role',
  min_role: 'moderator',
} as const satisfies PipelineCondition;

// The end of the Yes (then) or No (else) lane of the "only if" step "say".
function underSay(branch: 'then' | 'else') {
  return {
    parentId: 'say',
    branch,
    order: 0,
  } as const;
}

// The old form: 1 "say hi, only if a mod" (with or without "stop at a match"), 2 "after".
function oldForm(stopOnMatch: boolean): PipelineStep[] {
  return [
    step({
      id: 'say',
      condition: modsOnly,
      stop_on_match: stopOnMatch,
    }),
    step({
      id: 'after',
      order: 1,
      action: { type: 'send_message', message: 'after' },
    }),
  ];
}

type Walk = { ran: string[]; stopped: boolean };

// The engine's tree walk, reduced to the parts a check touches (PipelineEngine.cs): a leaf with a check is skipped
// when it fails (ExecuteLeafAsync :1754) and stops the run after it matched with stop_on_match (:1884-1887); an if
// runs its then or its else lane (:1658-1668); the stop action ends the run (StopAction.cs:27).
function walk(steps: PipelineStep[], passes: boolean): Walk {
  const result: Walk = { ran: [], stopped: false };
  const lane = (parent: string | null, branch: string | null) =>
    steps
      .filter((each) =>
        each.parent_step_id === parent && each.branch === branch)
      .sort((left, right) =>
        left.order - right.order);

  const run = (list: PipelineStep[]): void => {
    for (const each of list) {
      if (result.stopped) return;

      if (each.block_kind === 'if') {
        run(lane(each.id, passes
          ? 'then'
          : 'else'));

        continue;
      }

      if (each.condition !== null && !passes) continue;

      if (each.action.type === 'stop') {
        result.stopped = true;

        return;
      }

      result.ran.push(String(each.action.message));

      if (each.stop_on_match && each.condition !== null) {
        result.stopped = true;
      }
    }
  };

  run(lane(null, null));

  return result;
}

describe('an "only if" step read as a check', () => {
  it('is a plain step with a check; a block or a step without one is not', () => {
    expect(isOnlyIf(step({ condition: modsOnly }))).toBe(true);
    expect(isOnlyIf(step({}))).toBe(false);
    expect(isOnlyIf(step({ block_kind: 'if', condition: modsOnly }))).toBe(false);
  });

  it('shows a Yes lane that runs the step and a No lane that skips it, both under the step', () => {
    const lanes = onlyIfLanes(step({ id: 'say', condition: modsOnly }));

    expect(lanes.map((lane) =>
      [lane.kind, lane.parentId, lane.branch, lane.nodes.length])).toEqual([
      ['yes', 'say', 'then', 0],
      ['no', 'say', 'else', 0],
    ]);
  });
});

describe('adding a step under an "only if"', () => {
  it('makes a real check that holds the step under Yes and the new step under No, in one list', () => {
    const steps = oldForm(false);
    const added = [step({ id: 'new', action: { type: 'wait' } })];

    const next = insertSteps(steps, added, underSay('else'));

    const check = next.find((each) =>
      each.block_kind === 'if');

    expect(check).toMatchObject({
      id: 'say-check',
      parent_step_id: null,
      branch: null,
      order: 0,
      condition: modsOnly,
      stop_on_match: false,
    });

    expect(next.find((each) =>
      each.id === 'say')).toMatchObject({
      parent_step_id: 'say-check',
      branch: 'then',
      order: 0,
      condition: null,
      stop_on_match: false,
    });

    expect(next.find((each) =>
      each.id === 'new')).toMatchObject({
      parent_step_id: 'say-check',
      branch: 'else',
      order: 0,
    });

    expect(next.find((each) =>
      each.id === 'after')).toMatchObject({ parent_step_id: null, order: 1 });

    // The old list is left as it was, so the edit is one undo step.
    expect(steps[0]?.condition).toEqual(modsOnly);
  });

  it('adds under Yes after the step itself', () => {
    const added = [step({ id: 'new', action: { type: 'wait' } })];
    const next = insertSteps(oldForm(false), added, underSay('then'));

    expect(next.filter((each) =>
      each.branch === 'then').map((each) =>
      [each.id, each.order])).toEqual([
      ['say', 0],
      ['new', 1],
    ]);
  });

  it('keeps "stop at a match" as a Stop step at the end of Yes', () => {
    const next = insertSteps(oldForm(true), [], underSay('else'));

    expect(next.filter((each) =>
      each.branch === 'then').map((each) =>
      [each.action.type, each.order])).toEqual([
      ['send_message', 0],
      ['stop', 1],
    ]);
  });

  it('makes no check for a spot in an other lane', () => {
    const added = [step({ id: 'new', action: { type: 'wait' } })];
    const next = insertSteps(oldForm(false), added, {
      parentId: null,
      branch: null,
      order: 2,
    });

    expect(next.map((each) =>
      [each.id, each.block_kind, each.order])).toEqual([
      ['say', null, 0],
      ['after', null, 1],
      ['new', null, 2],
    ]);
  });
});

describe('the old form and the real check end the same', () => {
  it.each([
    { passes: true, stopOnMatch: false },
    { passes: false, stopOnMatch: false },
    { passes: true, stopOnMatch: true },
    { passes: false, stopOnMatch: true },
  ])('passes: $passes, stop at a match: $stopOnMatch', ({ passes, stopOnMatch }) => {
    const before = oldForm(stopOnMatch);
    const after = insertSteps(before, [], underSay('else'));

    expect(walk(after, passes)).toEqual(walk(before, passes));
  });

  it('runs and stops as the old form says in each case', () => {
    expect(walk(oldForm(false), true)).toEqual({ ran: ['hi', 'after'], stopped: false });
    expect(walk(oldForm(false), false)).toEqual({ ran: ['after'], stopped: false });
    expect(walk(oldForm(true), true)).toEqual({ ran: ['hi'], stopped: true });
    expect(walk(oldForm(true), false)).toEqual({ ran: ['after'], stopped: false });
  });
});

// A block with two paths, the first holding one step, as saved.
function blockWithPaths(kind: 'random_branch' | 'switch'): Pipeline {
  const caseKind = kind === 'random_branch'
    ? 'random_case'
    : 'switch_case';
  const path = (id: string, order: number, config: PipelineStep['block_config']) =>
    step({
      id,
      parent_step_id: 'block',
      block_kind: caseKind,
      order,
      block_config: config,
    });
  const steps = [
    step({ id: 'block', block_kind: kind }),
    path('first', 0, { weight: 1, match: 'a' }),
    path('second', 1, { weight: 3, match: 'b' }),
    step({
      id: 'say',
      parent_step_id: 'first',
      order: 0,
    }),
  ];

  return { id: 'p1', graph: { steps } } as unknown as Pipeline;
}

function pathIds(steps: PipelineStep[]): (string | null)[] {
  return steps
    .filter((each) =>
      each.parent_step_id === 'block')
    .sort((left, right) =>
      left.order - right.order)
    .map((each) =>
      each.id);
}

describe('adding and removing a path of a check', () => {
  it.each([
    { kind: 'random_branch', caseKind: 'random_case' },
    { kind: 'switch', caseKind: 'switch_case' },
  ] as const)('adds a $caseKind at the end of the $kind and one undo takes it back', ({ kind, caseKind }) => {
    const saved = shallowRef(blockWithPaths(kind));
    const draft = useStepDraft(saved);
    const end = laneEnd(draft.steps.value, 'block', null);

    const added = draft.add((mint) =>
      newPath(kind, mint), end);
    const path = draft.steps.value.find((each) =>
      each.id === added);

    expect(path?.block_kind).toBe(caseKind);
    expect([path?.parent_step_id, path?.order]).toEqual(['block', 2]);
    expect(pathIds(draft.steps.value)).toEqual(['first', 'second', added]);

    draft.undo();

    expect(pathIds(draft.steps.value)).toEqual(['first', 'second']);
    expect(draft.steps.value).toHaveLength(4);
  });

  it('starts a new random path at weight 1', () => {
    const [path] = newPath('random_branch', () => 'new');

    expect(path?.block_config).toEqual({ weight: 1 });
  });

  it('removes a path with its steps, numbers the paths again, and one undo brings them back', () => {
    const saved = shallowRef(blockWithPaths('random_branch'));
    const draft = useStepDraft(saved);

    draft.remove('first');

    expect(draft.steps.value.map((each) =>
      [each.id, each.order])).toEqual([['block', 0], ['second', 0]]);

    draft.undo();

    expect(draft.steps.value).toHaveLength(4);
    expect(pathIds(draft.steps.value)).toEqual(['first', 'second']);
  });

  it('keeps the last path: a check with one path cannot lose it', () => {
    expect(canRemovePath(1)).toBe(false);
    expect(canRemovePath(2)).toBe(true);
  });
});
