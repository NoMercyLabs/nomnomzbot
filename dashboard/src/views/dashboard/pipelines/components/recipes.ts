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

// Ready-made starting pipelines for the common streamer goals (the new pipeline dialog offers them). The
// numbers are neutral defaults the streamer edits; the reply texts come from the language files, so a recipe
// lists how many it needs and its builder receives them in order.
import type { PipelineStep } from '@/api/pipelines';

const COUNTER_KEY = 'redeem_count';
const EVERY_NTH = 5;
// One bonus reply in four runs: the weights of the two lanes of the random block.
const CHANCE_WEIGHT_BONUS = 1;
const CHANCE_WEIGHT_USUAL = 3;
const FOLLOW_UP_SECONDS = 5;

export type Recipe = {
  id: string;
  // How many reply texts the builder takes: dashboard.pipelines.recipes.<id>.reply1, reply2, ...
  replies: number;
  build: (replies: string[]) => PipelineStep[];
};

type Place = Pick<PipelineStep, 'parent_step_id' | 'branch' | 'order'>;

const top = (order: number) =>
  ({
    parent_step_id: null,
    branch: null,
    order,
  }) as const satisfies Place;

const inside = (parent: string, branch: string | null, order: number) =>
  ({
    parent_step_id: parent,
    branch,
    order,
  }) as const satisfies Place;

function step(id: string, place: Place, over: Partial<PipelineStep>): PipelineStep {
  return {
    id,
    block_kind: null,
    block_config: null,
    action: { type: 'block' },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
    ...place,
    ...over,
  };
}

const reply = (id: string, place: Place, message: string): PipelineStep =>
  step(id, place, { action: { type: 'send_reply', message } });

const adjustCounter = (id: string, order: number): PipelineStep =>
  step(id, top(order), { action: {
    type: 'adjust_viewer_data',
    key: COUNTER_KEY,
    delta: '1',
  } });

export const RECIPES = [
  {
    id: 'every_nth',
    replies: 1,
    build: ([message = '']) => [
      adjustCounter('count', 0),
      step('gate', top(1), {
        block_kind: 'if',
        condition: {
          type: 'comparison',
          operator: 'gte',
          left: `{viewer.data.${COUNTER_KEY}}`,
          right: String(EVERY_NTH),
          negate: false,
        },
      }),
      reply('reward', inside('gate', 'then', 0), message),
      step('reset', inside('gate', 'then', 1), { action: {
        type: 'set_viewer_data',
        key: COUNTER_KEY,
        value: '0',
      } }),
    ],
  },
  {
    id: 'chance_chain',
    replies: 2,
    build: ([bonus = '', usual = '']) => [
      step('chance', top(0), { block_kind: 'random_branch' }),
      step('case_bonus', inside('chance', null, 0), {
        block_kind: 'random_case',
        block_config: { weight: CHANCE_WEIGHT_BONUS },
      }),
      reply('bonus', inside('case_bonus', null, 0), bonus),
      step('case_usual', inside('chance', null, 1), {
        block_kind: 'random_case',
        block_config: { weight: CHANCE_WEIGHT_USUAL },
      }),
      reply('usual', inside('case_usual', null, 0), usual),
    ],
  },
  {
    id: 'random_reply',
    replies: 3,
    build: (messages) => [
      step('pick', top(0), { block_kind: 'random_branch' }),
      ...messages.flatMap((message, index) => [
        step(`case_${index + 1}`, inside('pick', null, index), {
          block_kind: 'random_case',
          block_config: { weight: 1 },
        }),
        reply(`reply_${index + 1}`, inside(`case_${index + 1}`, null, 0), message),
      ]),
    ],
  },
  {
    id: 'count_remember',
    replies: 1,
    build: ([message = '']) => [
      adjustCounter('count', 0),
      reply('say', top(1), message),
    ],
  },
  {
    id: 'greet_viewer',
    replies: 1,
    build: ([message = '']) => [reply('greet', top(0), message)],
  },
  {
    id: 'thank_raid',
    replies: 1,
    build: ([message = '']) => [
      step('thanks', top(0), { action: { type: 'send_message', message } }),
    ],
  },
  {
    id: 'follow_up',
    replies: 2,
    build: ([first = '', second = '']) => [
      reply('first', top(0), first),
      step('pause', top(1), { action: { type: 'wait', seconds: String(FOLLOW_UP_SECONDS) } }),
      step('second', top(2), { action: { type: 'send_message', message: second } }),
    ],
  },
  {
    id: 'args_or_hint',
    replies: 2,
    build: ([hint = '', answer = '']) => [
      step('check', top(0), {
        block_kind: 'if',
        condition: {
          type: 'comparison',
          operator: 'eq',
          left: '{args}',
          right: '',
          negate: false,
        },
      }),
      reply('hint', inside('check', 'then', 0), hint),
      reply('answer', inside('check', 'else', 0), answer),
    ],
  },
] as const satisfies Recipe[];

export type RecipeId = (typeof RECIPES)[number]['id'];
