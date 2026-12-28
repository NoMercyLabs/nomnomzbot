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

import { failed } from '@/api/errors';
import { lookup } from '@/lib/array';

import { errorText, fieldErrorLines, refusalProblems } from '../errors';

const words = {
  'errors.forbidden': 'No right.',
  'errors.invalid': 'Bad input.',
  'errors.next.forbidden': 'Ask the owner.',
} as const satisfies Record<string, string>;
const t = (key: string): string => lookup(words, key) ?? key;

describe('errorText', () => {
  it('shows the translated message and the server detail of a typed error', () => {
    const error = failed('warn', 403, { detail: 'You are not a moderator.' });

    expect(errorText(error, t)).toBe('No right. You are not a moderator. Ask the owner.');
  });

  it('shows only the translated message when the server gave no detail', () => {
    expect(errorText(failed('warn', 403), t)).toBe('No right. Ask the owner.');
  });

  it.each([
    ['PLAN_REQUIRED', 'Code scripts need the Base plan.'],
    ['QUOTA_EXCEEDED', 'This channel has used its TTS characters for this month.'],
  ])('shows the server text of %s alone, never the code or the generic refusal', (code, message) => {
    const error = failed('warn', 403, {
      status: 'error',
      message,
      code,
    });

    expect(errorText(error, t)).toBe(message);
  });

  it('keeps the generic message in front of a refusal whose code does not explain itself', () => {
    const error = failed('warn', 403, {
      status: 'error',
      message: 'You are not a moderator.',
      code: 'FORBIDDEN',
    });

    expect(errorText(error, t)).toBe('No right. You are not a moderator. Ask the owner.');
  });

  it('says a switched-off feature is off, not that the person has no right', () => {
    const error = failed('warn', 403, {
      status: 'error',
      message: 'Code scripts are disabled.',
      code: 'FEATURE_DISABLED',
    });

    expect(errorText(error, t)).toBe('errors.featureDisabled');
  });

  it('says where to disconnect a Discord server of the main channel, in its own words', () => {
    const error = failed('disconnect integration', 409, {
      status: 'error',
      message: 'Discord is linked to your main channel. Open that channel to disconnect it.',
      code: 'DISCORD_ON_MAIN_CHANNEL',
    });

    expect(errorText(error, t)).toBe('errors.discordOnMainChannel');
  });

  it('shows the message of a plain error', () => {
    expect(errorText(new Error('boom'), t)).toBe('boom');
  });
});

describe('fieldErrorLines', () => {
  it('lists every field message of a validation failure', () => {
    const error = failed('warn', 400, { errors: { Reason: ['Reason is required.'], Name: ['Too long.'] } });

    expect(fieldErrorLines(error)).toEqual(['Reason is required.', 'Too long.']);
  });

  it('is empty for an error without field errors', () => {
    expect(fieldErrorLines(new Error('boom'))).toEqual([]);
    expect(fieldErrorLines(failed('warn', 500))).toEqual([]);
  });
});

describe('refusalProblems', () => {
  it('lists the problems of a refusal that names several fields', () => {
    const problem = {
      reason: 'weight-out-of-range',
      field: 'followed',
      subject: '',
      value: 900,
      limit: 100,
    };
    const error = failed('raid-rules-save', 400, { data: { problems: [problem] } });

    expect(refusalProblems(error)).toEqual([problem]);
  });

  it('reads the single violation of a validator refusal as one problem whose reason is its key', () => {
    const error = failed('warn', 400, { data: { key: 'some.key', field: 'offenseWindowHours' } });

    expect(refusalProblems(error)).toEqual([{
      reason: 'some.key',
      field: 'offenseWindowHours',
      subject: '',
    }]);
  });

  it('reads a list of violations with their accepted range as problems whose reason is the key', () => {
    const error = failed('warn', 400, {
      data: {
        violations: [
          {
            key: 'spam.policy.error.outOfRange',
            field: 'accountAgeGateDays',
            minimum: 0,
            maximum: 365,
          },
          { key: 'spam.policy.error.maxWindowBelowWindow', field: 'maxWindowSeconds' },
        ],
      },
    });

    expect(refusalProblems(error)).toEqual([
      {
        reason: 'spam.policy.error.outOfRange',
        field: 'accountAgeGateDays',
        subject: '',
        minimum: 0,
        maximum: 365,
      },
      {
        reason: 'spam.policy.error.maxWindowBelowWindow',
        field: 'maxWindowSeconds',
        subject: '',
      },
    ]);
  });

  it('is empty for an error that names no field', () => {
    expect(refusalProblems(new Error('boom'))).toEqual([]);
    expect(refusalProblems(failed('warn', 500))).toEqual([]);
  });
});
