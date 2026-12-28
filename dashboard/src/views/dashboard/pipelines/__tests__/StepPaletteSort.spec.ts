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

import { flushPromises, mount, type VueWrapper } from '@vue/test-utils';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { flipSort } from '@/__tests__/listSortMenu';
import type { PipelineActionDescriptor } from '@/api/pipelines';
import { i18n } from '@/i18n';
import schemaEn from '@/i18n/schema/en.json';

import en from '../i18n/en.json';
import StepPalette from '../components/StepPalette.vue';

const action = (type: string, category: string): PipelineActionDescriptor => ({
  type,
  category: { key: category },
  description: { key: `${type}.description` },
  fields: [],
});

let mounted: VueWrapper | null = null;

beforeEach(() => {
  localStorage.clear();
  i18n.global.mergeLocaleMessage('en', en);
  i18n.global.mergeLocaleMessage('en', schemaEn);
});

afterEach(() => {
  mounted?.unmount();
  mounted = null;
  document.body.innerHTML = '';
});

async function open(): Promise<VueWrapper> {
  mounted = mount(StepPalette, {
    props: {
      actions: [
        action('b_step', 'chat'),
        action('a_step', 'chat'),
        action('c_step', 'chat'),
      ],
      readOnly: false,
      target: null,
    },
    global: { plugins: [i18n] },
    attachTo: document.body,
  });

  await flushPromises();

  return mounted;
}

const types = (wrapper: VueWrapper): string[] =>
  wrapper.findAll('[data-palette-action]').map((row) =>
    row.attributes('data-palette-action') ?? '');

// The real catalog words: a step's title, its description and its category come from the schema words.
const real = (type: string, category: string): PipelineActionDescriptor => ({
  type,
  category: { key: `pipeline.category.${category}` },
  description: { key: `pipeline.${type}.description` },
  fields: [],
});

const library: PipelineActionDescriptor[] = [
  real('send_message', 'chat'),
  real('send_reply', 'chat'),
  real('send_whisper', 'chat'),
  real('announce', 'chat'),
  real('play_tts', 'tts'),
  real('shoutout', 'stream'),
  real('start_raid', 'stream'),
  real('play_sound', 'sound'),
  real('play_game', 'games'),
  real('play_track_once', 'music'),
  real('song_request', 'music'),
  real('music_play', 'music'),
  real('song_skip', 'music'),
];

async function openLibrary(): Promise<VueWrapper> {
  mounted = mount(StepPalette, {
    props: {
      actions: library,
      readOnly: false,
      target: null,
    },
    global: { plugins: [i18n] },
    attachTo: document.body,
  });

  await flushPromises();

  return mounted;
}

async function search(text: string): Promise<void> {
  const input = document.body.querySelector<HTMLInputElement>('[data-step-palette] input')!;

  input.value = text;
  input.dispatchEvent(new Event('input'));
  await flushPromises();
}

// The rows a person sees, top to bottom: a row the search hides is left out.
const shown = (): string[] =>
  [...document.body.querySelectorAll<HTMLElement>('[data-palette-action]')]
    .filter((row) =>
      row.closest('[hidden]') === null)
    .map((row) =>
      row.dataset.paletteAction ?? '');

describe('StepPalette search', () => {
  it.each([
    ['shout', 'shoutout'],
    ['say', 'send_message'],
    ['play song', 'play_track_once'],
  ])('puts the right step first for "%s"', async (text: string, first: string) => {
    await openLibrary();
    await search(text);

    expect(shown()[0]).toBe(first);
  });

  it('explains every step with its description in the list', async () => {
    await openLibrary();

    const row = document.body.querySelector<HTMLElement>('[data-palette-action="shoutout"]')!;

    expect(row.querySelector('[data-palette-about]')?.textContent?.trim()).toBe('Give another channel a shoutout');
  });

  it('finds a step by its description too', async () => {
    await openLibrary();
    await search('give another channel');

    expect(shown()).toEqual(['shoutout']);
  });
});

describe('StepPalette sort', () => {
  it('opens A to Z and flipping reverses the steps', async () => {
    const wrapper = await open();

    expect(types(wrapper)).toEqual(['a_step', 'b_step', 'c_step']);

    await flipSort(wrapper.element);

    expect(types(wrapper)).toEqual(['c_step', 'b_step', 'a_step']);
  });
});
