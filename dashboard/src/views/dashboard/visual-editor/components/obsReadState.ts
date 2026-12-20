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

// Each state without a scene says its own reason: OBS is not set up, the bot cannot reach it, it has no scene, or
// it did not answer for this scene.
export type ObsReadState = 'loading' | 'notSetUp' | 'closed' | 'noScenes' | 'error' | 'ready';

export interface ObsReadInput {
  statusPending: boolean;
  obsOn: boolean;
  scenesPending: boolean;
  scenesError: boolean;
  sceneName: string | null;
  itemsPending: boolean;
  itemsError: boolean;
}

// What the canvas shows while it reads the scene from OBS.
export function obsReadState(input: ObsReadInput): ObsReadState {
  if (input.statusPending)
    return 'loading';

  if (!input.obsOn)
    return 'notSetUp';

  if (input.scenesError)
    return 'closed';

  if (input.itemsError)
    return 'error';

  if (input.scenesPending)
    return 'loading';

  // OBS answered without a scene to read, so the items request never starts.
  if (input.sceneName === null)
    return 'noScenes';

  return input.itemsPending
    ? 'loading'
    : 'ready';
}
