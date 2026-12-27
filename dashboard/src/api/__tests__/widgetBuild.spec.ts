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

import { fetchWidgetBuild, saveWidgetProject, type WidgetProject } from '../widgetCode';

type Answer = {
  data?: unknown;
  error?: unknown;
  response: { ok: boolean; status: number };
};

const http = vi.hoisted(() => ({
  GET: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
  PUT: vi.fn<(path: string, init: unknown) => Promise<Answer>>(),
}));

vi.mock('../client', () => ({ client: http }));

beforeEach(() => {
  http.GET.mockReset();
});

describe('a widget build read', () => {
  it('asks the channel for the widget build with the session alone, never a token, never a stored copy', async () => {
    http.GET.mockResolvedValue({ data: 'mount();', response: { ok: true, status: 200 } });

    const build = await fetchWidgetBuild('c1', 'w1');

    expect(build).toBe('mount();');

    expect(http.GET).toHaveBeenCalledWith('/api/v{version}/channels/{channelId}/widgets/{widgetId}/build', {
      params: { path: {
        version: '1',
        channelId: 'c1',
        widgetId: 'w1',
      } },
      parseAs: 'text',
      cache: 'no-store',
    });
  });

  it('refuses when the bot refuses, so the preview builds the code itself', async () => {
    http.GET.mockResolvedValue({ error: { message: 'gone' }, response: { ok: false, status: 404 } });

    await expect(fetchWidgetBuild('c1', 'w1')).rejects.toThrow('gone');
  });
});

describe('a widget save', () => {
  it('names the file and line of each build error the bot reports', async () => {
    http.PUT.mockResolvedValue({
      error: {
        message: 'The widget does not build.',
        data: { errors: [{
          message: 'Unexpected token',
          file: 'App.vue',
          line: 3,
        }] },
      },
      response: { ok: false, status: 400 },
    });

    const saved = await saveWidgetProject('c1', 'w1', {} as WidgetProject);

    expect(saved.errors).toEqual([{
      message: 'Unexpected token',
      file: 'App.vue',
      line: 3,
    }]);
  });
});
