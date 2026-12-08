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
import { emmetPlaceAfter, expandedAbbreviation } from '../monaco/emmet';

vi.mock('monaco-editor/editor/editor.api.js', () => ({}));

describe('where Emmet answers', () => {
  it.each([
    ['in the text of a template', '<template>\n  <div>\n    te', 'vue', 'markup'],
    ['after a v-if with a > in it', '<template>\n  <div v-if="a > 0">\n te', 'vue', 'markup'],
    ['after a script block', '<script>\nif (a < b) {}\n</script>\n\nte', 'vue', 'markup'],
    ['in a page', '<body>\n  te', 'html', 'markup'],
    ['in a style rule', '<style scoped>\n.a {\n  m10', 'vue', 'stylesheet'],
    ['in a css file', '.a {\n  m10', 'css', 'stylesheet'],
    ['not in a tag', '<template>\n  <div cl', 'vue', undefined],
    ['not in an attribute', '<template>\n  <div v-if="a > te', 'vue', undefined],
    ['not in {{ }}', '<template>\n  <p>{{ te', 'vue', undefined],
    ['not in a comment', '<template>\n  <!-- te', 'vue', undefined],
    ['not in a script', '<script setup lang="ts">\nte', 'vue', undefined],
    ['not in a selector', '.a {}\nte', 'css', undefined],
  ])('%s', (_name, before, language, place) => {
    expect(emmetPlaceAfter(before, language)).toBe(place);
  });
});

describe('what Emmet writes', () => {
  it.each([
    ['template', 'markup', '<template>${1}</template>'],
    ['div.row>p*2', 'markup', '<div class="row">\n  <p>${1}</p>\n  <p>${2}</p>\n</div>'],
    ['hello', 'markup', undefined],
    ['m10', 'stylesheet', 'margin: 10px;'],
    ['zzzz', 'stylesheet', undefined],
  ] as const)('%s', (abbreviation, type, text) => {
    expect(expandedAbbreviation(abbreviation, type)).toBe(text);
  });
});
