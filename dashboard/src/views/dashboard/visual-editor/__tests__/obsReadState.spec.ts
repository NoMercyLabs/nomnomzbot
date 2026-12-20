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
import { obsReadState, type ObsReadInput } from '../components/obsReadState';

// A disabled query stays pending forever, so "items pending" alone never means "still reading".
const connected = {
  statusPending: false,
  obsOn: true,
  scenesPending: false,
  scenesError: false,
  sceneName: 'Main',
  itemsPending: false,
  itemsError: false,
} as const satisfies ObsReadInput;

describe('obsReadState', () => {
  it('says OBS has no scenes when it answers with none, instead of reading forever', () => {
    expect(obsReadState({
      ...connected,
      sceneName: null,
      itemsPending: true,
    })).toBe('noScenes');
  });

  it('keeps reading while the status or the scene list is still on its way', () => {
    expect(obsReadState({ ...connected, statusPending: true })).toBe('loading');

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

  it('says closed when OBS did not answer the scene list', () => {
    expect(obsReadState({ ...connected, scenesError: true })).toBe('closed');
  });

  it('says error when OBS answered the scenes but not the items of the scene', () => {
    expect(obsReadState({ ...connected, itemsError: true })).toBe('error');
  });

  it('says not set up when OBS is switched off for the channel', () => {
    expect(obsReadState({ ...connected, obsOn: false })).toBe('notSetUp');
  });
});
