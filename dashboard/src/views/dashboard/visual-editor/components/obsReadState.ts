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

export type ObsReadState = 'loading' | 'error' | 'off' | 'ready';

export interface ObsReadInput {
  live: boolean;
  fixtureLoaded: boolean;
  statusPending: boolean;
  obsOn: boolean;
  scenesPending: boolean;
  scenesError: boolean;
  sceneName: string | null;
  itemsPending: boolean;
  itemsError: boolean;
}

export interface SavedInput {
  live: boolean;
  fixtureLoaded: boolean;
  statusPending: boolean;
  obsOn: boolean;
  scenesPending: boolean;
  scenesError: boolean;
  sceneCount: number;
}

// The live setup shows the saved scene collection once OBS has answered that it cannot give its scenes.
export function readsSaved(input: SavedInput): boolean {
  if (!input.live || !input.fixtureLoaded || input.statusPending)
    return false;

  if (!input.obsOn || input.scenesError)
    return true;

  return !input.scenesPending && input.sceneCount === 0;
}

// What the canvas shows while it reads the scene from OBS.
export function obsReadState(input: ObsReadInput): ObsReadState {
  if (!input.live)
    return input.fixtureLoaded
      ? 'ready'
      : 'loading';

  if (input.statusPending)
    return 'loading';

  if (!input.obsOn)
    return 'off';

  if (input.scenesError || input.itemsError)
    return 'error';

  if (input.scenesPending)
    return 'loading';

  // OBS answered without a scene to read, so the items request never starts.
  if (input.sceneName === null)
    return 'off';

  return input.itemsPending
    ? 'loading'
    : 'ready';
}
