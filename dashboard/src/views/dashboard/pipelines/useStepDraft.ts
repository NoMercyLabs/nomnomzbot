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
// Unsaved steps are never replaced: another person's save waits in `theirs` until the person picks one.
import { useRefHistory } from '@vueuse/core';
import { computed, ref, watch, type ComputedRef, type Ref } from 'vue';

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
  // The version the draft is built on; a save sends it, so a save on top of a newer version is refused.
  basedOn: Ref<string | undefined>;
  // Another person's saved version, waiting while the person has unsaved steps.
  theirs: Ref<SavedVersion | null>;
  // Asks keep mine or load theirs about this saved version, as when a save was refused.
  ask: (saved: SavedSteps) => void;
  // Keeps the own steps, now built on their version, so the next save goes through.
  keepMine: () => void;
  // Puts their steps in as one edit, so one Undo brings the own steps back.
  loadTheirs: () => void;
};

const mint = newId;

// What the draft reads of a saved list: a pipeline, or any owner of one graph (a platform definition's payload).
export type SavedSteps = Pick<Pipeline, 'id' | 'graph'> & Partial<Pick<Pipeline, 'updatedAt'>>;

// One saved version of the steps, ready to put in the draft.
export type SavedVersion = {
  steps: PipelineStep[];
  updatedAt: string | undefined;
};

export function useStepDraft(saved: Ref<SavedSteps | undefined>) {
  // Vue's deep unwrap of the recursive JSON value type is unbounded, so the ref is typed as the list it holds.
  const steps = ref([]) as Ref<PipelineStep[]>;
  const baseline = ref('[]');
  const basedOn = ref<string>();
  // Holds a step list too, so it is typed the same way as the steps.
  const theirs = ref(null) as Ref<SavedVersion | null>;
  // The steps of the save in flight: the version that answers it is the own save, not someone else's.
  let sending: string | null = null;
  const clipboard = ref([]) as Ref<PipelineStep[]>;
  // Recorded at once: a deferred record of the load would land after clear() and let Undo empty the list.
  const history = useRefHistory(steps, { capacity: 50, flush: 'sync' });
  const dirty = computed(() => JSON.stringify(steps.value) !== baseline.value);

  function versionOf(source: SavedSteps) {
    return {
      steps: numberLanes(withIds(source.graph.steps, mint)),
      updatedAt: source.updatedAt,
    } as const satisfies SavedVersion;
  }

  // The saved version the draft now builds on; the own steps stay as they are.
  function settle(version: SavedVersion): void {
    baseline.value = JSON.stringify(version.steps);
    basedOn.value = version.updatedAt;
    theirs.value = null;
  }

  function load(version: SavedVersion): void {
    steps.value = version.steps;
    settle(version);
    history.clear();
  }

  function receive(version: SavedVersion): void {
    const incoming = JSON.stringify(version.steps);
    const newer = version.updatedAt !== basedOn.value;

    // The same steps as saved before (a save of other fields), or the own steps saved or being saved.
    if (incoming === baseline.value || incoming === JSON.stringify(steps.value)) {
      if (newer || sending !== null) {
        settle(version);
      }

      if (newer) {
        sending = null;
      }

      return;
    }

    // The answer to the own save: the steps saved are the ones sent, so it is no change by someone else.
    if (newer && sending !== null) {
      const unchanged = JSON.stringify(steps.value) === sending;

      sending = null;
      settle(version);

      if (unchanged) {
        load(version);
      }

      return;
    }

    // An optimistic copy of the own save keeps the old version stamp: it is not a new saved version.
    if (!newer) return;

    if (dirty.value) {
      theirs.value = version;
    } else {
      load(version);
    }
  }

  let loadedId: string | undefined;

  const savedVersion = computed(() =>
    saved.value && JSON.stringify([
      saved.value.id,
      saved.value.updatedAt,
      saved.value.graph.steps,
    ]));

  // Another pipeline or the first load replaces the draft; another saved version of this one is received.
  watch(savedVersion, () => {
    const source = saved.value;

    if (!source) return;

    if (source.id === loadedId) {
      receive(versionOf(source));

      return;
    }

    loadedId = source.id;
    load(versionOf(source));
  }, { immediate: true });

  return {
    steps,
    dirty,
    canUndo: history.canUndo,
    canRedo: history.canRedo,
    undo: history.undo,
    redo: history.redo,
    basedOn,
    theirs,
    ask: (source: SavedSteps) => {
      theirs.value = versionOf(source);
    },
    keepMine: () => {
      const version = theirs.value;

      if (version) {
        settle(version);
      }
    },
    loadTheirs: () => {
      const version = theirs.value;

      if (!version) return;

      steps.value = version.steps;
      settle(version);
    },
    // Puts a restored draft in as one edit, so one Undo returns to the steps before it.
    replace: (restored: PipelineStep[]) => {
      steps.value = restored;
    },
    // Marks the steps as sent while the save runs. A failed save leaves the draft and its undo as they are and
    // puts back the version it was built on, so the edits read as unsaved again.
    keepOnFailure: async <Result>(
      write: (edited: PipelineStep[]) => Promise<Result>,
    ): Promise<Result> => {
      const edited = steps.value;
      const before = baseline.value;

      sending = JSON.stringify(edited);

      try {
        return await write(edited);
      } catch (error: unknown) {
        sending = null;
        baseline.value = before;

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
