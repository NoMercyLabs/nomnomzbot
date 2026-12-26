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

// The flat step list the bot stores, read as the tree the engine walks (PipelineEngine.ExecuteBlockAsync):
// if and try split their children by branch then/else, switch and random_branch hold one case step per
// lane, and loop and detached_step run all their children as one lane.
import type { InjectionKey, Ref } from 'vue';

import type { BlockKind, PipelineStep } from '@/api/pipelines';
import { merge } from '@/lib/array';

import type { Spot } from './stepEdits';

// Set by the page: true folds the lanes of every card, false opens them all; one card still folds on its own.
export const FOLD_ALL: InjectionKey<Ref<boolean>> = Symbol('fold-all');

export type LaneKind = 'yes' | 'no' | 'works' | 'fails' | 'each' | 'case' | 'path' | 'alone';

export type StepLane = {
  kind: LaneKind;
  // The case step of a switch or random lane: it carries the match or the weight.
  head: PipelineStep | null;
  nodes: StepNode[];
  // Where a step added to this lane goes: under the block or its case step, on the block's branch.
  parentId: string | null;
  branch: string | null;
  // A random path's whole-percent share of the picks; the shares of one random branch add up to 100.
  share: number | null;
};

export type StepNode = {
  step: PipelineStep;
  // "3" at the top, "3.1" inside a lane of step 3.
  number: string;
  // Unique within the tree, unlike the number (every switch case has a "3.1") and the step id (the bot saves a
  // plain step without one): "3:0.1" is the first step in lane 0 of step 3.
  key: string;
  lanes: StepLane[];
};

type Place = { number: string; key: string };

type Siblings = Map<string | null, PipelineStep[]>;

const BRANCH_LANES = {
  if: ['yes', 'no'],
  try: ['works', 'fails'],
} as const satisfies Partial<Record<BlockKind, [LaneKind, LaneKind]>>;

const BRANCH_OF = {
  yes: 'then',
  no: 'else',
  works: 'then',
  fails: 'else',
} as const;

type BranchLane = LaneKind & keyof typeof BRANCH_OF;

function byParent(steps: PipelineStep[]): Siblings {
  const groups = new Map();

  for (const step of steps) {
    const list = groups.get(step.parent_step_id) ?? [];

    list.push(step);
    groups.set(step.parent_step_id, list);
  }

  for (const list of groups.values()) {
    list.sort((left: PipelineStep, right: PipelineStep) =>
      left.order - right.order);
  }

  return groups;
}

function childrenOf(step: PipelineStep, groups: Siblings): PipelineStep[] {
  return step.id === null
    ? []
    : (groups.get(step.id) ?? []);
}

// The prefix the steps of one lane of a node continue from.
function laneStart(place: Place, lane: number) {
  return { number: `${place.number}.`, key: `${place.key}:${lane}.` } as const satisfies Place;
}

function nodesOf(steps: PipelineStep[], groups: Siblings, start: Place): StepNode[] {
  return steps.map((step, index) =>
    nodeOf(step, groups, { number: `${start.number}${index + 1}`, key: `${start.key}${index + 1}` }));
}

function weightOf(head: PipelineStep): number {
  return Number(head.block_config?.weight ?? 1);
}

// Whole percents of the weights that add up to 100: each takes its rounded-down share, and the points left go to
// the largest remainders. No weight to share gives every path 0.
export function pathShares(weights: number[]): number[] {
  const total = weights.reduce((sum, weight) =>
    sum + Math.max(weight, 0), 0);

  if (total <= 0)
    return weights.map(() =>
      0);

  const exact = weights.map((weight) =>
    (Math.max(weight, 0) / total) * 100);
  const shares = exact.map((value) =>
    Math.floor(value));
  const left = 100 - shares.reduce((sum, share) =>
    sum + share, 0);
  const byRemainder = exact
    .map((value, index) =>
      ({ index, rest: value - Math.floor(value) }))
    .sort((first, second) =>
      second.rest - first.rest);

  for (const { index } of byRemainder.slice(0, left)) {
    shares[index] = (shares[index] ?? 0) + 1;
  }

  return shares;
}

function caseLanes(step: PipelineStep, groups: Siblings, place: Place): StepLane[] {
  const children = childrenOf(step, groups);
  const random = step.block_kind === 'random_branch';
  const shares = pathShares(children.map(weightOf));

  return children.map((head, lane) =>
    ({
      kind: random
        ? 'path'
        : 'case',
      head,
      nodes: nodesOf(childrenOf(head, groups), groups, laneStart(place, lane)),
      parentId: head.id,
      branch: null,
      share: random
        ? (shares[lane] ?? 0)
        : null,
    }));
}

function lanesOf(step: PipelineStep, groups: Siblings, place: Place): StepLane[] {
  const children = childrenOf(step, groups);

  if (step.block_kind === 'if' || step.block_kind === 'try') {
    return BRANCH_LANES[step.block_kind].map((kind: BranchLane, lane: number) => {
      const inLane = children.filter((child) =>
        child.branch === BRANCH_OF[kind]);

      return {
        kind,
        head: null,
        nodes: nodesOf(inLane, groups, laneStart(place, lane)),
        parentId: step.id,
        branch: BRANCH_OF[kind],
        share: null,
      };
    });
  }

  if (step.block_kind === 'switch' || step.block_kind === 'random_branch')
    return caseLanes(step, groups, place);

  if (step.block_kind === 'loop' || step.block_kind === 'detached_step') {
    const kind = step.block_kind === 'loop'
      ? 'each'
      : 'alone';

    return [{
      kind,
      head: null,
      nodes: nodesOf(children, groups, laneStart(place, 0)),
      parentId: step.id,
      branch: null,
      share: null,
    }];
  }

  return [];
}

function nodeOf(step: PipelineStep, groups: Siblings, place: Place) {
  return {
    step,
    ...place,
    lanes: lanesOf(step, groups, place),
  } as const satisfies StepNode;
}

export function buildStepTree(steps: PipelineStep[]): StepNode[] {
  const groups = byParent(steps);

  return nodesOf(groups.get(null) ?? [], groups, { number: '', key: '' });
}

// The key the case step of a switch or random lane opens under.
export function headKey(blockKey: string, lane: number): string {
  return `${blockKey}:${lane}`;
}

// The case step of a switch or random lane: its settings open in the details, but it is no step of a lane.
export function isLaneHead(step: PipelineStep): boolean {
  return step.block_kind === 'switch_case' || step.block_kind === 'random_case';
}

// What a search visits inside a node: each lane's case step, when it has one, and the steps of the lane.
function innerNodes(node: StepNode): StepNode[] {
  return node.lanes.flatMap((lane, index) => {
    const head = lane.head
      ? [{
          step: lane.head,
          number: node.number,
          key: headKey(node.key, index),
          lanes: [],
        }]
      : [];

    return merge(head, lane.nodes);
  });
}

function findWhere(nodes: StepNode[], test: (node: StepNode) => boolean): StepNode | undefined {
  for (const node of nodes) {
    if (test(node))
      return node;

    const inner = findWhere(innerNodes(node), test);

    if (inner)
      return inner;
  }

  return undefined;
}

// The node with this key anywhere in the tree, lanes included.
export function findNode(nodes: StepNode[], key: string): StepNode | undefined {
  return findWhere(nodes, (node: StepNode) =>
    node.key === key);
}

// The weights of every path in the random branch this case step belongs to, in lane order; empty when the step
// is no path of a random branch.
export function pathWeights(nodes: StepNode[], caseId: string | null): number[] {
  return randomLanes(nodes, caseId).flatMap((lane) =>
    lane.head
      ? [weightOf(lane.head)]
      : []);
}

// The place of this case step among the paths of its random branch; -1 when the step is no path of one.
export function pathPosition(nodes: StepNode[], caseId: string | null): number {
  return randomLanes(nodes, caseId).findIndex((lane) =>
    lane.head?.id === caseId);
}

function randomLanes(nodes: StepNode[], caseId: string | null): StepLane[] {
  if (caseId === null)
    return [];

  const branch = findWhere(nodes, (node: StepNode) =>
    node.step.block_kind === 'random_branch' && node.lanes.some((lane) => lane.head?.id === caseId));

  return branch?.lanes ?? [];
}

export function findStepNode(nodes: StepNode[], id: string): StepNode | undefined {
  return findWhere(nodes, (node: StepNode) =>
    node.step.id === id);
}

export type MoveDirection = 'up' | 'down' | 'left' | 'right';

// Where a step sits: its lane, its place in it, and the same for the block that holds that lane.
type Where = {
  siblings: StepNode[];
  index: number;
  lane: Pick<StepLane, 'parentId' | 'branch'>;
  owner: Where | null;
};

const TOP_LANE = { parentId: null, branch: null } as const satisfies Pick<StepLane, 'parentId' | 'branch'>;

function locate(
  nodes: StepNode[],
  lane: Where['lane'],
  id: string,
  owner: Where | null,
): Where | undefined {
  for (const [index, node] of nodes.entries()) {
    const here = {
      siblings: nodes,
      index,
      lane,
      owner,
    } as const satisfies Where;

    if (node.step.id === id)
      return here;

    for (const inner of node.lanes) {
      const found = locate(inner.nodes, inner, id, here);

      if (found)
        return found;
    }
  }

  return undefined;
}

// The place a keyboard move takes the step to, or null when that move has nowhere to go. Up and down step one
// place in the lane, left leaves the block to just after it, right enters the block above at the end of its
// first lane.
export function keyboardSpot(nodes: StepNode[], id: string, direction: MoveDirection) {
  const where = locate(nodes, TOP_LANE, id, null);

  if (!where)
    return null;

  const { index, lane, owner, siblings } = where;

  if (direction === 'up' || direction === 'down') {
    const order = direction === 'up'
      ? index - 1
      : index + 1;

    return order < 0 || order >= siblings.length
      ? null
      : {
        parentId: lane.parentId,
        branch: lane.branch,
        order,
      } as const satisfies Spot;
  }

  if (direction === 'left') {
    return owner
      ? {
        parentId: owner.lane.parentId,
        branch: owner.lane.branch,
        order: owner.index + 1,
      } as const satisfies Spot
      : null;
  }

  const inner = siblings[index - 1]?.lanes[0];

  return inner
    ? {
      parentId: inner.parentId,
      branch: inner.branch,
      order: inner.nodes.length,
    } as const satisfies Spot
    : null;
}

// "Step 3 of 5": the step's place among the steps of its lane.
export function locateStep(nodes: StepNode[], id: string) {
  const where = locate(nodes, TOP_LANE, id, null);

  return where
    ? { position: where.index + 1, total: where.siblings.length } as const
    : null;
}
