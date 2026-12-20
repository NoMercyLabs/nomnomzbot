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
  layoutUnavailable: null,
  layoutLoaded: false,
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

  it('tells OBS closed, the bridge down and no scene collection apart, from the reason the bot gives', () => {
    const silent = {
      ...connected,
      scenesPending: true,
      sceneName: null,
      itemsPending: true,
    } as const;

    expect(obsReadState({ ...silent, layoutUnavailable: 'NotConnected' })).toBe('closed');
    expect(obsReadState({ ...silent, layoutUnavailable: 'BridgeOffline' })).toBe('bridgeDown');
    expect(obsReadState({ ...silent, layoutUnavailable: 'NoSceneCollection' })).toBe('noScenes');
    expect(obsReadState({ ...silent, layoutUnavailable: 'Timeout' })).toBe('error');
  });

  it('says error when OBS answered the scenes but not the items of the scene', () => {
    expect(obsReadState({ ...connected, itemsError: true })).toBe('error');
  });

  it('is ready when the layout answer carries the scene, whatever the scene list says', () => {
    const layoutAnswered = {
      ...connected,
      layoutLoaded: true,
      sceneName: null,
    } as const;

    expect(obsReadState(layoutAnswered)).toBe('ready');

    expect(obsReadState({
      ...layoutAnswered,
      scenesError: true,
      itemsError: true,
    })).toBe('ready');
  });

  it('still says the reason when the layout answer holds no layout', () => {
    expect(obsReadState({
      ...connected,
      layoutLoaded: false,
      layoutUnavailable: 'NoSceneCollection',
    })).toBe('noScenes');
  });

  it('says not set up when OBS is switched off for the channel', () => {
    expect(obsReadState({ ...connected, obsOn: false })).toBe('notSetUp');
  });
});
