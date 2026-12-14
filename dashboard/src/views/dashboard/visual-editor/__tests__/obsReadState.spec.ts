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
import {
  obsReadState,
  readsSaved,
  type ObsReadInput,
  type SavedInput,
} from '../components/obsReadState';

// A disabled query stays pending forever, so "items pending" alone never means "still reading".
const connected = {
  live: true,
  fixtureLoaded: false,
  statusPending: false,
  obsOn: true,
  scenesPending: false,
  scenesError: false,
  sceneName: 'Main',
  itemsPending: false,
  itemsError: false,
} as const satisfies ObsReadInput;

describe('obsReadState', () => {
  it('says OBS is off when it answers with no scenes, instead of reading forever', () => {
    expect(obsReadState({
      ...connected,
      sceneName: null,
      itemsPending: true,
    })).toBe('off');
  });

  it('keeps reading while the scene list is still on its way', () => {
    expect(obsReadState({
      ...connected,
      scenesPending: true,
      sceneName: null,
      itemsPending: true,
    })).toBe('loading');
  });

  it('reads the items of the chosen scene, then is ready', () => {
    expect(obsReadState({ ...connected, itemsPending: true })).toBe('loading');
    expect(obsReadState(connected)).toBe('ready');
  });

  it('reports an OBS that did not answer', () => {
    expect(obsReadState({ ...connected, scenesError: true })).toBe('error');
  });

  it('says off when OBS is switched off for the channel', () => {
    expect(obsReadState({ ...connected, obsOn: false })).toBe('off');
  });
});

const reachable = {
  live: true,
  fixtureLoaded: true,
  statusPending: false,
  obsOn: true,
  scenesPending: false,
  scenesError: false,
  sceneCount: 3,
} as const satisfies SavedInput;

describe('readsSaved', () => {
  it('shows the saved collection when OBS is closed, so the widgets stay on the canvas', () => {
    expect(readsSaved({ ...reachable, obsOn: false })).toBe(true);
    expect(readsSaved({ ...reachable, scenesError: true })).toBe(true);
    expect(readsSaved({ ...reachable, sceneCount: 0 })).toBe(true);
  });

  it('reads OBS itself when it answers with scenes', () => {
    expect(readsSaved(reachable)).toBe(false);
  });

  it('waits for OBS to answer before falling back', () => {
    expect(readsSaved({
      ...reachable,
      obsOn: false,
      statusPending: true,
    })).toBe(false);

    expect(readsSaved({
      ...reachable,
      scenesPending: true,
      sceneCount: 0,
    })).toBe(false);
  });

  it('never falls back without a saved collection, or for a mocked setup', () => {
    expect(readsSaved({
      ...reachable,
      obsOn: false,
      fixtureLoaded: false,
    })).toBe(false);

    expect(readsSaved({
      ...reachable,
      obsOn: false,
      live: false,
    })).toBe(false);
  });
});
