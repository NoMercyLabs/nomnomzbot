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

import { mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { nextTick } from 'vue';

import { widgetSettingsHost } from '@/lib/widgetSettingsHost';

import Stage from '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/stage.vue';

// A flash the pipeline sends without a color takes the color the streamer set in the widget; the soft red
// is only for when no valid color is left. The overlay SDK (`NomNomz`) is the outside world, stubbed here.
type Handler = (data: unknown) => void;

const handlers: Record<string, Handler> = {};

let wrapper: VueWrapper;

function mountStage(saved: Record<string, unknown>): void {
  vi.stubGlobal('NomNomz', {
    ...widgetSettingsHost(saved),
    on: (type: string, cb: Handler): void => {
      handlers[type] = cb;
    },
    off: (type: string): void => {
      delete handlers[type];
    },
  });

  wrapper = mount(Stage, { attachTo: document.body });
}

async function flash(color?: string): Promise<string> {
  handlers['stage_effect']!({
    preset: 'flash',
    durationMs: 800,
    ...(color === undefined
      ? {}
      : { color }),
  });

  await nextTick();

  return (wrapper.find('.flash').element as HTMLElement).style.background;
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date('2026-12-20T12:00:00Z'));
});

afterEach(() => {
  wrapper.unmount();
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('stage widget: the color of a flash', () => {
  it('takes the accent color the streamer set when the pipeline sends none', async () => {
    mountStage({ accentColor: '#0000ff' });

    expect(await flash()).toBe('rgb(0, 0, 255)');
  });

  it('lets a color from the pipeline win over the streamer setting', async () => {
    mountStage({ accentColor: '#0000ff' });

    expect(await flash('#00ff88')).toBe('rgb(0, 255, 136)');
  });

  it('falls back to the soft red when neither the pipeline nor the setting has a color', async () => {
    mountStage({ accentColor: 'not a color' });

    expect(await flash()).toBe('rgb(229, 115, 115)');
  });
});
