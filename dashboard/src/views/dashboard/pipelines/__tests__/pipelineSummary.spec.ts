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
import { beforeAll, describe, expect, it } from 'vitest';

import type { PipelineStep } from '@/api/pipelines';
import { i18n } from '@/i18n';

import en from '../i18n/en.json';
import { pipelineSummary } from '../components/pipelineSummary';
import { buildStepTree } from '../components/stepTree';
import type { Words } from '../components/stepWords';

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

// A check on the viewer count with one step in its yes lane, then a wait.
const steps: PipelineStep[] = [
  step({
    id: 'check',
    block_kind: 'if',
    action: { type: 'if' },
    condition: {
      type: 'comparison',
      operator: 'gt',
      left: '{args.count}',
      right: '2',
      negate: false,
    },
  }),
  step({
    id: 'hi',
    parent_step_id: 'check',
    branch: 'then',
    action: { type: 'send_message', message: 'hi there' },
  }),
  step({
    id: 'pause',
    order: 1,
    action: { type: 'wait' },
  }),
];

const words = {
  t: (key, named) =>
    i18n.global.t(key, named ?? {}),
  te: (key) =>
    i18n.global.te(key),
} as const satisfies Words;

beforeAll(() => {
  i18n.global.mergeLocaleMessage('en', en);
});

describe('the pipeline in plain words', () => {
  it('reads as one sentence: what starts it, then the steps with their check', () => {
    const { sentence } = pipelineSummary(
      buildStepTree(steps),
      [{ kind: 'event', name: 'Follow' }],
      words,
    );

    expect(sentence).toBe(
      'When Follow happens, then a check whether this is true ({args.count} is more than 2), then Wait.',
    );
  });

  it('says a check without a rule has none yet', () => {
    const bare = buildStepTree([step({
      id: 'check',
      block_kind: 'if',
      action: { type: 'if' },
    })]);

    expect(pipelineSummary(bare, [], words).sentence).toBe(
      'Nothing starts this pipeline yet. If it did: a check that has no rule yet.',
    );
  });

  it('outlines the order the steps run in, with the lane of the check inside', () => {
    const { outline } = pipelineSummary(buildStepTree(steps), [], words);

    expect(outline).toEqual([
      {
        number: '1',
        depth: 0,
        text: 'If, otherwise (Only if {args.count} is more than 2)',
      },
      {
        number: '1.1',
        depth: 1,
        text: 'Yes: Send message',
      },
      {
        number: '2',
        depth: 0,
        text: 'Wait',
      },
    ]);
  });

  it('says plainly that a pipeline with no steps does nothing, and one with no start never starts', () => {
    expect(pipelineSummary([], [], words).sentence).toBe('This pipeline has no steps yet.');

    const lonely = buildStepTree(steps.slice(2));

    expect(pipelineSummary(lonely, [], words).sentence).toBe(
      'Nothing starts this pipeline yet. If it did: Wait.',
    );
  });
});
