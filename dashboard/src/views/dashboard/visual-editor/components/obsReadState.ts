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

// Each state without a scene says its own reason: OBS is not set up, the bot cannot reach it, the bridge to it is
// down, it has no scene, or it did not answer for this scene.
export type ObsReadState =
  | 'loading' |
  'notSetUp' |
  'closed' |
  'bridgeDown' |
  'noScenes' |
  'error' |
  'ready';

// The reason the bot gives when its layout answer holds no layout (ObsLayoutUnavailableReason).
export type LayoutUnavailable = 'NotConnected' | 'BridgeOffline' | 'NoSceneCollection' | 'Timeout';

export interface ObsReadInput {
  statusPending: boolean;
  obsOn: boolean;
  scenesPending: boolean;
  scenesError: boolean;
  sceneName: string | null;
  itemsPending: boolean;
  itemsError: boolean;
  layoutUnavailable: LayoutUnavailable | null;
  layoutLoaded: boolean;
}

// The state the bot's own reason names, when it gave one.
const REASON_STATES = {
  NotConnected: 'closed',
  BridgeOffline: 'bridgeDown',
  NoSceneCollection: 'noScenes',
  Timeout: 'error',
} as const satisfies Record<LayoutUnavailable, ObsReadState>;

// What the canvas shows while it reads the scene from OBS.
export function obsReadState(input: ObsReadInput): ObsReadState {
  if (input.statusPending)
    return 'loading';

  if (!input.obsOn)
    return 'notSetUp';

  if (input.layoutUnavailable !== null)
    return REASON_STATES[input.layoutUnavailable];

  // A layout the bot answered already holds the scene, so a failing scene list cannot hide it.
  if (input.layoutLoaded)
    return 'ready';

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
