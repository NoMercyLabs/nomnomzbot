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
import { beforeAll, describe, expect, it } from 'vitest';

import { i18n } from '@/i18n';

import StreamStage from '../components/StreamStage.vue';
import words from '../i18n/en.json';

// The home page's words load with its route; this part is mounted without one.
beforeAll(() => {
  i18n.global.mergeLocaleMessage('en', words);
});

function stageWith(placed: string[]): VueWrapper {
  return mount(StreamStage, {
    props: { placed },
    global: { plugins: [i18n], stubs: { LiveWidget: true } },
  });
}

function rows(wrapper: VueWrapper): number {
  return wrapper.findAll('[data-stage-sources] p').length;
}

// Stoney, 2026-12-22: "expand the obs mockup so it does not grow or shrink when a source is added or removed".
describe('the OBS window of the home page', () => {
  it('keeps the same number of rows in the Sources dock, however many overlays are on the stream', () => {
    const none = stageWith([]);
    const one = stageWith(['chat_box']);
    const all = stageWith(['now_playing', 'goal_bar', 'alerts', 'chat_box']);

    expect(one.findAll('[data-stage-source]')).toHaveLength(1);
    expect(all.findAll('[data-stage-source]')).toHaveLength(4);
    expect(rows(one)).toBe(rows(all));
    expect(rows(none)).toBe(rows(all));
  });

  it('fills the room of a source that is not there with an empty row, under the real ones', () => {
    const one = stageWith(['chat_box']);
    const texts = one.findAll('[data-stage-sources] p').map((row) => row.text());

    expect(texts[0]).not.toBe('');
    expect(texts.at(-1)).toBe('');
    expect(one.findAll('[data-stage-spare]').length).toBeGreaterThan(0);
  });
});
