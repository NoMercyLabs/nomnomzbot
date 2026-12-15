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

// The steps the person is changing on the workbench, apart from the saved pipeline until Save. Every edit
// replaces the list, so each one is a single undo step. A fresh load or a save starts a clean history.
import { useRefHistory } from '@vueuse/core';
import { computed, nextTick, ref, watch, type ComputedRef, type Ref } from 'vue';

import type { Pipeline, PipelineStep } from '@/api/pipelines';
import { newId } from '@/lib/id';

import {
  copySteps,
  duplicateStep,
  insertSteps,
  laneEnd,
  moveStep,
  numberLanes,
  pasteSteps,
  patchStep,
  removeStep,
  withIds,
  type MintId,
  type Spot,
  type StepPatch,
} from './components/stepEdits';

// Makes the new step, with the steps inside it, from fresh ids.
export type MakeSteps = (mint: MintId) => PipelineStep[];

export type StepDraft = {
  steps: Ref<PipelineStep[]>;
  dirty: ComputedRef<boolean>;
  canUndo: Ref<boolean>;
  canRedo: Ref<boolean>;
  undo: () => void;
  redo: () => void;
  replace: (restored: PipelineStep[]) => void;
  // Runs a save of the steps; when it fails, the edits come back over the rolled-back saved steps.
  keepOnFailure: <Result>(write: (steps: PipelineStep[]) => Promise<Result>) => Promise<Result>;
  remove: (id: string) => void;
  duplicate: (id: string) => void;
  // Keeps the step with everything inside it for a paste.
  copy: (id: string) => void;
  // Whether a copy is waiting.
  copied: ComputedRef<boolean>;
  // Puts the copy in as new steps right after the step, or at the end of the top level; gives the new step's id.
  paste: (afterId?: string | null) => string | null;
  patch: (id: string, patch: StepPatch) => void;
  // Moves the step with everything inside it to the spot.
  move: (id: string, spot: Spot) => void;
  // Adds at the spot, or at the end of the top level; gives the new step's id.
  add: (make: MakeSteps, spot?: Spot) => string | null;
};

const mint = newId;

// What the draft reads of a saved list: a pipeline, or any owner of one graph (a platform definition's payload).
export type SavedSteps = Pick<Pipeline, 'id' | 'graph'>;

export function useStepDraft(saved: Ref<SavedSteps | undefined>) {
  // Vue's deep unwrap of the recursive JSON value type is unbounded, so the ref is typed as the list it holds.
  const steps = ref([]) as Ref<PipelineStep[]>;
  const baseline = ref('[]');
  const clipboard = ref([]) as Ref<PipelineStep[]>;
  // Recorded at once: a deferred record of the load would land after clear() and let Undo empty the list.
  const history = useRefHistory(steps, { capacity: 50, flush: 'sync' });

  // Only other saved steps replace the draft: turning the pipeline off keeps the unsaved edits.
  const savedSteps = computed(() =>
    saved.value && JSON.stringify([saved.value.id, saved.value.graph.steps]));

  watch(savedSteps, () => {
    const pipeline = saved.value;

    if (!pipeline) return;

    steps.value = numberLanes(withIds(pipeline.graph.steps, mint));
    baseline.value = JSON.stringify(steps.value);
    history.clear();
  }, { immediate: true });

  return {
    steps,
    dirty: computed(() => JSON.stringify(steps.value) !== baseline.value),
    canUndo: history.canUndo,
    canRedo: history.canRedo,
    undo: history.undo,
    redo: history.redo,
    // Puts a restored draft in as one edit, so one Undo returns to the steps before it.
    replace: (restored: PipelineStep[]) => {
      steps.value = restored;
    },
    // An optimistic save rolls the saved steps back on failure, and new saved steps replace the draft; the edits
    // are put back once that has happened, so a failed save never throws away what a person built.
    keepOnFailure: async <Result>(
      write: (edited: PipelineStep[]) => Promise<Result>,
    ): Promise<Result> => {
      const edited = steps.value;

      try {
        return await write(edited);
      } catch (error: unknown) {
        await nextTick();
        steps.value = edited;

        throw error;
      }
    },
    remove: (id: string) => {
      steps.value = removeStep(steps.value, id);
    },
    duplicate: (id: string) => {
      steps.value = duplicateStep(steps.value, id, mint);
    },
    copy: (id: string) => {
      clipboard.value = copySteps(steps.value, id);
    },
    copied: computed(() =>
      clipboard.value.length > 0),
    paste: (afterId?: string | null) => {
      if (clipboard.value.length === 0)
        return null;

      const after = steps.value.find((step) =>
        step.id === afterId);
      const spot: Spot = after
        ? {
            parentId: after.parent_step_id,
            branch: after.branch,
            order: after.order + 1,
          }
        : laneEnd(steps.value, null, null);
      const known = new Set(steps.value.map((step) =>
        step.id));
      const pasted = pasteSteps(steps.value, clipboard.value, spot, mint);

      steps.value = pasted;

      return pasted.find((step) =>
        !known.has(step.id))?.id ?? null;
    },
    patch: (id: string, patch: StepPatch) => {
      steps.value = patchStep(steps.value, id, patch);
    },
    move: (id: string, spot: Spot) => {
      const moved = moveStep(steps.value, id, spot);

      // A refused or same-place move is no change, so it is no undo step either.
      if (JSON.stringify(moved) === JSON.stringify(steps.value)) return;

      steps.value = moved;
    },
    add: (make: MakeSteps, spot?: Spot) => {
      const added = make(mint);

      steps.value = insertSteps(steps.value, added, spot ?? laneEnd(steps.value, null, null));

      return added[0]?.id ?? null;
    },
  } as const satisfies StepDraft;
}
