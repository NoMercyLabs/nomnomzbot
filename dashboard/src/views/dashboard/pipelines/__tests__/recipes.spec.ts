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

import en from '../i18n/en.json';
import { RECIPES } from '../components/recipes';
import { buildStepTree } from '../components/stepTree';

const words = en.dashboard.pipelines.recipes as Record<string, Record<string, string>>;

// The action types the bot registers (server: ICommandAction.ActionType), the blocks aside.
const KNOWN_ACTIONS = [
  'send_reply',
  'send_message',
  'wait',
  'adjust_viewer_data',
  'set_viewer_data',
  'block',
];

function textsOf(id: string, count: number): string[] {
  return Array.from({ length: count }, (_, index) =>
    words[id]?.[`reply${index + 1}`] ?? '');
}

describe('the ready-made pipelines', () => {
  it('offers more than the four it started with, each with a title and a description', () => {
    expect(RECIPES.length).toBeGreaterThan(4);

    const unnamed = RECIPES.filter(
      (recipe) => !words[recipe.id]?.title || !words[recipe.id]?.description,
    );

    expect(unnamed.map((recipe) => recipe.id)).toEqual([]);
  });

  it.each(RECIPES.map((recipe) =>
    recipe.id))('builds %s into steps the bot can save: known actions, set fields, parents that exist', (id) => {
    const recipe = RECIPES.find((one) =>
      one.id === id)!;
    const replies = textsOf(id, recipe.replies);
    const steps = recipe.build(replies);
    const ids = steps.map((one) =>
      one.id);

    expect(replies.every((text) =>
      text !== '')).toBe(true);

    expect(new Set(ids).size).toBe(ids.length);

    const says = steps.filter(
      (one) => one.action.type === 'send_reply' || one.action.type === 'send_message',
    );
    const guards = steps.filter((one) => one.block_kind === 'if');
    const unknown = steps.filter((one) => !KNOWN_ACTIONS.includes(one.action.type));
    const orphans = steps.filter(
      (one) => one.parent_step_id !== null && !ids.includes(one.parent_step_id),
    );

    expect(unknown).toEqual([]);
    expect(orphans).toEqual([]);
    expect(says.filter((one) => String(one.action.message ?? '').trim() === '')).toEqual([]);
    expect(guards.filter((one) => one.condition === null)).toEqual([]);

    // The editor numbers every step: none is left outside the tree.
    const numbered = JSON.stringify(buildStepTree(steps)).match(/"step":/g)?.length ?? 0;

    // A case step is the head of its lane, not a numbered step of its own.
    const heads = steps.filter((one) => one.block_kind === 'random_case').length;

    expect(numbered).toBe(steps.length - heads);
  });
});
