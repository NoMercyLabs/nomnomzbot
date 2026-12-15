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

import { describe, expect, it, vi } from 'vitest';

import type { ChatLine } from '@/api/chat';

import { tokenAt } from '../composerSuggest';
import { buildSlashTargets, isInterceptedSlash, parseSlash, runSlash, type SlashActions, type SlashTarget } from '../slashCommands';

const targets: SlashTarget[] = [{
  userId: 'u1',
  username: 'viewer_one',
  displayName: 'Viewer_One',
  lastMessageId: 'm9',
}];

const actions = () => ({
  ban: vi.fn<SlashActions['ban']>().mockResolvedValue(undefined),
  unban: vi.fn<SlashActions['unban']>().mockResolvedValue(undefined),
  timeout: vi.fn<SlashActions['timeout']>().mockResolvedValue(undefined),
  remove: vi.fn<SlashActions['remove']>().mockResolvedValue(undefined),
}) as const satisfies SlashActions;

describe('parseSlash', () => {
  it('reads a timeout with seconds and a reason', () => {
    expect(parseSlash('/timeout @Bob 30 too loud')).toEqual({
      ok: true,
      command: 'timeout',
      args: {
        target: 'Bob',
        seconds: 30,
        reason: 'too loud',
      },
    });
  });

  it('defaults a timeout to 600 seconds', () => {
    expect(parseSlash('/timeout bob')).toMatchObject({ ok: true, args: { seconds: 600, reason: null } });
  });

  it('refuses a bad number of seconds', () => {
    expect(parseSlash('/timeout bob 0')).toMatchObject({ ok: false, reason: { key: 'badSeconds' } });
  });

  it('says a known Twitch command is not available yet', () => {
    expect(parseSlash('/slow 30')).toMatchObject({ ok: false, reason: { key: 'unavailable' } });
  });

  it('refuses an unknown command and a missing name', () => {
    expect(parseSlash('/nope')).toMatchObject({ ok: false, reason: { key: 'unknownCommand' } });
    expect(parseSlash('/ban')).toMatchObject({ ok: false, reason: { key: 'missingTarget' } });
  });
});

describe('runSlash', () => {
  it('bans the resolved user id', async () => {
    const calls = actions();

    const result = await runSlash('/ban viewer_one spam', targets, calls);

    expect(result.done).toBe(true);

    expect(calls.ban).toHaveBeenCalledWith({
      targetUserId: 'u1',
      scope: 'this_channel',
      reason: 'spam',
    });
  });

  it('deletes the latest message of the user', async () => {
    const calls = actions();

    await runSlash('/delete Viewer_One', targets, calls);

    expect(calls.remove).toHaveBeenCalledWith('m9');
  });

  it('refuses an unknown user without calling anything', async () => {
    const calls = actions();

    const result = await runSlash('/ban ghost', targets, calls);

    expect(result).toMatchObject({ done: false, reason: { key: 'unknownTarget' } });
    expect(calls.ban).not.toHaveBeenCalled();
  });

  it('reports a failing call as a refusal, never a throw', async () => {
    const calls = actions();

    calls.timeout.mockRejectedValue(new Error('403'));

    expect(await runSlash('/timeout viewer_one', targets, calls)).toMatchObject({
      done: false,
      reason: { key: 'failed' },
    });
  });

  it.each(['/nope', '/slow 5', '/ban', '/ban ghost'])('%s never succeeds as a send', async (line) => {
    const result = await runSlash(line, targets, actions());

    expect(result.done).toBe(false);
  });
});

describe('buildSlashTargets', () => {
  const line = (id: string, userId: string, extra: Partial<ChatLine> = {}): ChatLine =>
    ({
      id,
      userId,
      username: userId,
      displayName: userId,
      ...extra,
    }) as ChatLine;

  it('keeps the newest message id per user', () => {
    const result = buildSlashTargets([line('old', 'u1'), line('other', 'u2'), line('new', 'u1')]);

    expect(result.find((target) => target.userId === 'u1')?.lastMessageId).toBe('new');
    expect(result).toHaveLength(2);
  });

  it('skips removed lines and non-chat kinds', () => {
    const result = buildSlashTargets([
      line('real', 'u1'),
      line('gone', 'u1', { removed: 'deleted' }),
      line('event', 'u1', { kind: 'reward' as ChatLine['kind'] }),
    ]);

    expect(result[0]?.lastMessageId).toBe('real');
  });
});

describe('isInterceptedSlash', () => {
  it.each(['/ban bob', '/slow 5', '/TIMEOUT bob'])('%s is a command line', (text) => {
    expect(isInterceptedSlash(text)).toBe(true);
  });

  it.each(['/me waves', '/shrug', 'hello /ban', '/'])('%s is sent as chat', (text) => {
    expect(isInterceptedSlash(text)).toBe(false);
  });
});

describe('slash token', () => {
  it('opens only at the start of the line', () => {
    expect(tokenAt('/ti', 3)).toMatchObject({
      trigger: '/',
      query: 'ti',
      start: 0,
    });

    expect(tokenAt('hello /ti', 9)).toBeNull();
    expect(tokenAt('/ban bob', 8)).toBeNull();
  });
});
