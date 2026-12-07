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

import { changedValues, testEventFields } from '../test-event';

const CHEER = {
  id: 'CheerEvent',
  label: 'channel.cheer (BitBaron)',
  variables: {
    'user.id': '100000006',
    bits: '500',
    message: 'Great stream!',
    also_said: ' They also said: "Great stream!"',
    anonymous: 'false',
    provider: 'twitch',
    user: 'BitBaron',
    'user.name': 'bitbaron',
    target: 'bitbaron',
    'target.name': 'bitbaron',
    'target.displayname': 'BitBaron',
  },
} as const;

const COMMAND = {
  id: 'command',
  label: 'command (SampleViewer)',
  variables: {
    user: 'SampleViewer',
    'user.name': 'sampleviewer',
    'user.role': 'viewer',
    message: '!command',
    target: '',
    args: '',
    'args.count': '0',
  },
} as const;

describe('testEventFields', () => {
  it('gives each value its own control, with one viewer field and the ids last', () => {
    const fields = testEventFields(CHEER, []).map(({ name, kind }) => [name, kind]);

    expect(fields).toEqual([
      ['user', 'text'],
      ['bits', 'number'],
      ['message', 'text'],
      ['anonymous', 'switch'],
      ['user.id', 'text'],
      ['provider', 'text'],
    ]);
  });

  it('leaves the role and the typed words of a chat command to their own fields', () => {
    expect(testEventFields(COMMAND, []).map((field) => field.name)).toEqual(['user']);
  });

  it('adds the values the code reads that the event does not have', () => {
    expect(testEventFields(null, ['mood'])).toEqual([{
      name: 'mood',
      kind: 'text',
      value: '',
    }]);

    expect(testEventFields(CHEER, ['bits', 'user.name', 'mood']).filter((field) => field.name === 'mood')).toHaveLength(1);
    expect(testEventFields(CHEER, ['user.name']).some((field) => field.name === 'user.name')).toBe(false);
  });
});

describe('changedValues', () => {
  it('renames the viewer in every value that holds the name, logins in small letters', () => {
    expect(changedValues(CHEER, 'user', 'KitteCat')).toEqual({
      user: 'KitteCat',
      'user.name': 'kittecat',
      target: 'kittecat',
      'target.name': 'kittecat',
      'target.displayname': 'KitteCat',
    });
  });

  it('keeps the read-aloud sentence in step with the message', () => {
    expect(changedValues(CHEER, 'message', 'Hi')).toEqual({ message: 'Hi', also_said: ' They also said: "Hi"' });
    expect(changedValues(CHEER, 'message', '')).toEqual({ message: '', also_said: '' });
  });

  it('changes only the one value otherwise', () => {
    expect(changedValues(CHEER, 'bits', '5')).toEqual({ bits: '5' });
    expect(changedValues(null, 'mood', 'happy')).toEqual({ mood: 'happy' });
  });
});
