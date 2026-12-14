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

// The visual editor's canvas runs each widget's saved build, as its OBS source does (Stoney 2026-12-14: "the initial
// load time is way too long").
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { fetchWidgetBuild } from '../widgetCode';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
}));

vi.mock('../client', () => ({ client: http }));

const OVERLAY = 'https://nomnomz.bot/overlay?widgetId=w1&token=overlay-token';

beforeEach(() => {
  http.GET.mockReset();
});

describe('a widget build read', () => {
  it('asks for the widget build with the token of its overlay address, never from a stored copy', async () => {
    http.GET.mockResolvedValue({ data: 'mount();', response: { ok: true, status: 200 } });

    const build = await fetchWidgetBuild('w1', OVERLAY);

    expect(build).toBe('mount();');

    expect(http.GET).toHaveBeenCalledWith('/api/v{version}/overlay/bundle/{widgetId}', {
      params: {
        path: { version: '1', widgetId: 'w1' },
        query: { token: 'overlay-token' },
      },
      parseAs: 'text',
      cache: 'no-store',
    });
  });

  it('refuses when the bot refuses, so the canvas shows the widget failed', async () => {
    http.GET.mockResolvedValue({ error: { message: 'gone' }, response: { ok: false, status: 404 } });

    await expect(fetchWidgetBuild('w1', OVERLAY)).rejects.toThrow();
  });
});
