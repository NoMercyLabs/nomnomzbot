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

import { mount } from '@vue/test-utils';
import { expect, it } from 'vitest';

import { i18n } from '@/i18n';

import ComposerSuggestions from '../components/ComposerSuggestions.vue';
import type { Suggestion } from '../composerSuggest';

function emote(insert: string, provider: string): Suggestion {
  return {
    kind: 'emote',
    label: insert,
    insert,
    image: null,
    provider,
    skins: [],
  };
}

// Two providers may hold an emote with the same code. Stoney 2026-12-23: "I have duplicate commands listed".
it('leaves no old row behind when a list with two equal words gets shorter', async () => {
  const twin = [emote('peepoHey', '7tv'), emote('peepoHey', 'bttv')];
  const list = mount(ComposerSuggestions, {
    props: {
      listId: 'list',
      active: 0,
      suggestions: [emote('peepoClap', '7tv'), ...twin, emote('peepoSad', '7tv')],
    },
    global: { plugins: [i18n] },
  });

  await list.setProps({ suggestions: [...twin].reverse() });
  await list.setProps({ suggestions: twin.slice(0, 1) });

  expect(list.findAll('[role="option"]').map((row) => row.attributes('data-suggestion')))
    .toEqual(['peepoHey']);
});
