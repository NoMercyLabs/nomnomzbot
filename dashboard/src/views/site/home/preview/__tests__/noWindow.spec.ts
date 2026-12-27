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

import { afterEach, describe, expect, it, vi } from 'vitest';

import { openOAuthPopup } from '@/lib/oauthPopup';

import { answer } from '../fakeApi';

const channel = '/api/v1/channels/sample-channel';

type SignInReply = { data: { authorizeUrl: string } };

afterEach(() => {
  vi.restoreAllMocks();
});

// Reconnect and Change account on the live example open the address the sample answers with.
describe('a sign-in clicked in the live example', () => {
  it.each([
    ['POST', `${channel}/integrations/spotify/connect`],
    ['GET', `${channel}/bot/connect`],
  ] as const)('%s %s opens no window', async (method, path) => {
    const open = vi.spyOn(window, 'open').mockReturnValue(null);
    const reply = answer(method, new URL(path, 'http://localhost'));
    const body: SignInReply = await reply!.json();

    const handled = openOAuthPopup(body.data.authorizeUrl, () => {});

    expect(open).not.toHaveBeenCalled();
    // True keeps the caller from taking the whole tab to that address instead.
    expect(handled).toBe(true);
  });
});
