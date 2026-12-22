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
import { nextTick, shallowRef } from 'vue';

import type { Pipeline, PipelineStep } from '@/api/pipelines';

import { useStepDraft } from '../useStepDraft';

function step(id: string, order: number): PipelineStep {
  return {
    id,
    parent_step_id: null,
    branch: null,
    block_kind: null,
    block_config: null,
    order,
    action: { type: 'wait' },
    condition: null,
    continue_on_error: false,
    stop_on_match: false,
  };
}

const pipeline = {
  id: 'p1',
  name: 'Roast',
  isEnabled: true,
  updatedAt: '2026-12-22T10:00:00Z',
  graph: { steps: [step('a', 0), step('b', 1)] },
} as unknown as Pipeline;

// The same pipeline as another person saved it later, with other steps.
const theirs = {
  ...pipeline,
  updatedAt: '2026-12-22T10:05:00Z',
  graph: { steps: [step('c', 0)] },
} as const satisfies Pipeline;

function stepIds(steps: PipelineStep[]): (string | null)[] {
  return steps.map((item) =>
    item.id);
}

describe('the step draft', () => {
  it('keeps unsaved edits when only the pipeline around the steps changes', async () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    draft.remove('b');
    saved.value = { ...pipeline, isEnabled: false };
    await nextTick();

    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.dirty.value).toBe(true);
    expect(draft.canUndo.value).toBe(true);
  });

  it('keeps the edits when a save fails and the saved steps roll back', async () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    draft.remove('b');

    // An optimistic save puts the edit in the cache, then the failure rolls the cache back to the old steps.
    const failing = draft.keepOnFailure(async (steps) => {
      saved.value = { ...pipeline, graph: { steps } };
      await nextTick();
      saved.value = pipeline;

      throw new Error('Bad graph');
    });

    await expect(failing).rejects.toThrow('Bad graph');
    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.dirty.value).toBe(true);
  });

  it('takes the saved steps when the bot sends other steps and nothing is unsaved', async () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    saved.value = theirs;
    await nextTick();

    expect(stepIds(draft.steps.value)).toEqual(['c']);
    expect(draft.dirty.value).toBe(false);
    expect(draft.canUndo.value).toBe(false);
    expect(draft.basedOn.value).toBe(theirs.updatedAt);
  });

  it('leaves unsaved steps and their undo alone when someone else saves, and asks', async () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    draft.remove('b');
    saved.value = theirs;
    await nextTick();

    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.dirty.value).toBe(true);
    expect(draft.canUndo.value).toBe(true);
    expect(draft.basedOn.value).toBe(pipeline.updatedAt);
    expect(draft.theirs.value?.updatedAt).toBe(theirs.updatedAt);

    // Load theirs is one edit: one Undo brings the own steps back.
    draft.loadTheirs();

    expect(stepIds(draft.steps.value)).toEqual(['c']);
    expect(draft.dirty.value).toBe(false);
    expect(draft.theirs.value).toBeNull();
    expect(draft.basedOn.value).toBe(theirs.updatedAt);

    draft.undo();

    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.dirty.value).toBe(true);
  });

  it('keeps the own steps on keep mine, built on their version so the next save goes through', async () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    draft.remove('b');
    saved.value = theirs;
    await nextTick();
    draft.keepMine();

    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.dirty.value).toBe(true);
    expect(draft.canUndo.value).toBe(true);
    expect(draft.theirs.value).toBeNull();
    expect(draft.basedOn.value).toBe(theirs.updatedAt);
  });

  it('asks the same question when a save is refused because a newer version exists', () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    draft.remove('b');
    draft.ask(theirs);

    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.canUndo.value).toBe(true);
    expect(draft.theirs.value?.updatedAt).toBe(theirs.updatedAt);
  });

  it('reads its own save as no change by someone else', async () => {
    const saved = shallowRef<Pipeline | undefined>(pipeline);
    const draft = useStepDraft(saved);

    draft.remove('b');

    // The optimistic copy keeps the old version stamp; the answer of the server carries a new one.
    await draft.keepOnFailure(async (steps) => {
      saved.value = { ...pipeline, graph: { steps } };
      await nextTick();
      saved.value = { ...theirs, graph: { steps } };
      await nextTick();
    });

    expect(stepIds(draft.steps.value)).toEqual(['a']);
    expect(draft.dirty.value).toBe(false);
    expect(draft.theirs.value).toBeNull();
    expect(draft.basedOn.value).toBe(theirs.updatedAt);
  });

  it('makes a move one undo step, and redo applies it again', () => {
    const draft = useStepDraft(shallowRef<Pipeline | undefined>(pipeline));
    const before = JSON.stringify(draft.steps.value);

    draft.move('a', {
      parentId: null,
      branch: null,
      order: 1,
    });

    const moved = JSON.stringify(draft.steps.value);

    expect(draft.steps.value.map((item) =>
      `${item.id}:${item.order}`)).toEqual(['a:1', 'b:0']);

    expect(draft.dirty.value).toBe(true);

    draft.undo();

    expect(JSON.stringify(draft.steps.value)).toBe(before);
    expect(draft.canUndo.value).toBe(false);

    draft.redo();

    expect(JSON.stringify(draft.steps.value)).toBe(moved);
  });
});
