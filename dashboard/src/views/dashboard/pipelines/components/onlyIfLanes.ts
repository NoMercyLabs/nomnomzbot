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

// The old "only if" form, a plain step with its own check, shown as a check with a Yes and a No lane. It stays
// as it is saved until a step goes into one of its lanes; then it becomes a real If block that ends the same.
import type { PipelineStep } from '@/api/pipelines';

import { newBlock } from './newSteps';
import type { MintId } from './stepEdits';
import type { StepLane } from './stepTree';

// The blocks that hold one case step per path; a person adds and removes those paths.
export const PATH_BLOCKS = ['switch', 'random_branch'] as const;

export type PathBlock = (typeof PATH_BLOCKS)[number];

// One new path of a switch or random block, the same case step the block starts with (weight 1 for a random path).
export function newPath(kind: PathBlock, mint: MintId): PipelineStep[] {
  return newBlock(kind, mint).slice(-1);
}

// A block keeps at least one path, so the last one has no remove.
export function canRemovePath(pathCount: number): boolean {
  return pathCount > 1;
}

export function isOnlyIf(step: PipelineStep): boolean {
  return step.block_kind === null && step.condition !== null;
}

function onlyIfLane(step: PipelineStep, kind: 'yes' | 'no', branch: 'then' | 'else') {
  return {
    kind,
    head: null,
    nodes: [],
    parentId: step.id,
    branch,
    share: null,
  } as const satisfies StepLane;
}

// Both lanes hang under the step itself, so an add to one of them names the step to turn into a check.
export function onlyIfLanes(step: PipelineStep): StepLane[] {
  return [onlyIfLane(step, 'yes', 'then'), onlyIfLane(step, 'no', 'else')];
}

// The check takes the step's place; its id comes from the step's, as ids are link keys only.
function checkFor(step: PipelineStep, id: string) {
  return {
    ...step,
    id: `${id}-check`,
    block_kind: 'if',
    block_config: null,
    action: { type: 'if' },
    continue_on_error: false,
    stop_on_match: false,
  } as const satisfies PipelineStep;
}

function insideCheck(step: PipelineStep, id: string) {
  return {
    ...step,
    parent_step_id: `${id}-check`,
    branch: 'then',
    order: 0,
    condition: null,
    stop_on_match: false,
  } as const satisfies PipelineStep;
}

// "Stop at a match" ends the run after the step ran; inside the check that is a Stop step right after it.
function stopAfter(step: PipelineStep, id: string) {
  return {
    ...insideCheck(step, id),
    id: `${id}-stop`,
    order: 1,
    action: { type: 'stop' },
    continue_on_error: false,
  } as const satisfies PipelineStep;
}

function realCheckOf(step: PipelineStep, id: string): PipelineStep[] {
  const stop = step.stop_on_match
    ? [stopAfter(step, id)]
    : [];

  return [checkFor(step, id), insideCheck(step, id), ...stop];
}

// The steps with the "only if" step turned into a real check that holds it under Yes, and the check's id; null
// when the id names no "only if" step.
export function asRealCheck(steps: PipelineStep[], id: string | null) {
  const step = steps.find((each) =>
    id !== null && each.id === id);

  if (!step || id === null || !isOnlyIf(step))
    return null;

  const converted = steps.flatMap((each) =>
    each.id === id
      ? realCheckOf(step, id)
      : [each]);

  return { steps: converted, checkId: `${id}-check` } as const;
}
