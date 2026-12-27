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

// A whole pipeline in plain words: one sentence ("When someone types !hi, then Send message, then Wait"), and
// an outline of the order the engine walks the steps in, with each check's lanes inside.
import type { StepNode } from './stepTree';
import {
  conditionSentence,
  laneTitle,
  ruleList,
  stepTitle,
  type StartSource,
  type Words,
} from './stepWords';

export type OutlineLine = {
  // "3" at the top, "3.1" inside a lane of step 3; the same numbers the cards carry.
  number: string;
  // 0 at the top; one more for each lane the line sits inside.
  depth: number;
  text: string;
};

export type PipelineSummary = {
  sentence: string;
  outline: OutlineLine[];
};

const page = 'dashboard.pipelines.workbench';

function stepText(node: StepNode, words: Words): string {
  const title = stepTitle(node.step, words);

  return node.step.condition
    ? words.t(`${page}.summary.guarded`, {
        title,
        condition: conditionSentence(node.step.condition, words),
      })
    : title;
}

// A check's own title ("If, otherwise") reads as nonsense inside the sentence, so it says what it checks.
function sentencePart({ step }: StepNode, words: Words): string | null {
  if (step.block_kind !== 'if')
    return null;

  const rules = step.condition
    ? ruleList(step.condition, words)
    : null;

  return rules === null
    ? words.t(`${page}.summary.checkEmpty`)
    : words.t(`${page}.summary.check`, { rules });
}

function outlineOf(nodes: StepNode[], depth: number, words: Words, prefix: string): OutlineLine[] {
  return nodes.flatMap((node) => {
    const own = {
      number: node.number,
      depth,
      text: `${prefix}${stepText(node, words)}`,
    } as const satisfies OutlineLine;
    const inside = node.lanes.flatMap((lane, index) =>
      outlineOf(lane.nodes, depth + 1, words, `${laneTitle(lane, index, words)}: `));

    return [own, ...inside];
  });
}

function startPhrase(sources: StartSource[], words: Words): string {
  const named = sources.map((source) =>
    words.t(`${page}.starts.${source.kind}`, { name: source.name }));

  return named.join(` ${words.t(`${page}.summary.or`)} `);
}

export function pipelineSummary(
  tree: StepNode[],
  sources: StartSource[],
  words: Words,
) {
  const outline = outlineOf(tree, 0, words, '');

  if (tree.length === 0)
    return { sentence: words.t(`${page}.summary.empty`), outline } as const satisfies PipelineSummary;

  const steps = tree
    .map((node) =>
      sentencePart(node, words) ?? stepText(node, words))
    .join(words.t(`${page}.summary.then`));

  const sentence = sources.length === 0
    ? words.t(`${page}.summary.noStart`, { steps })
    : words.t(`${page}.summary.when`, { start: startPhrase(sources, words), steps });

  return { sentence, outline } as const satisfies PipelineSummary;
}
