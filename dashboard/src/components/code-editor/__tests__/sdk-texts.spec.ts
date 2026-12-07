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
import { sdkTextsOf } from '../monaco/sdk-texts';

function found(code: string, isVue = false) {
  return sdkTextsOf(code, isVue).map((text) => ({
    text: code.slice(text.start, text.end),
    action: text.action,
    field: text.field,
  }));
}

describe('the texts the code hands to the bot', () => {
  it('names the action and the setting of a text, also an empty one', () => {
    expect(found('NomNomz.actions.invoke(\'jar_contribute\', { jar_id: \'\', amount: 0 })'))
      .toEqual([{
        text: '',
        action: 'jar_contribute',
        field: 'jar_id',
      }]);
  });

  it('reads a call through the widget\'s own function, and the texts of a list', () => {
    expect(found('act("x", { tags: ["a", "b"], deep: { c: "d" } })')).toEqual([
      {
        text: 'a',
        action: 'x',
        field: 'tags',
      },
      {
        text: 'b',
        action: 'x',
        field: 'tags',
      },
      {
        text: 'd',
        action: 'x',
        field: null,
      },
    ]);
  });

  it('finds the text in the script of a vue file at its own place, not in the page part', () => {
    const vue = '<template><p>render(\'no\')</p></template>\n<script setup lang="ts">\nt.render(\'{user}\')\n</script>';

    expect(found(vue, true)).toEqual([{
      text: '{user}',
      action: null,
      field: null,
    }]);
  });

  it('gives the pieces of a text with code in it, without the code', () => {
    const code = 't.render(`a ${b} c ${d} e`)';

    expect(found(code).map((piece) => piece.text)).toEqual(['a ', ' c ', ' e']);
    expect(sdkTextsOf(code, false).every((piece) => !piece.whole)).toBe(true);
  });

  it('knows the other settings and the names the call fills in', () => {
    const [text] = sdkTextsOf('act(\'x\', { scene: \'Game\', item: \'\' }, { \'bsod.user\': name })', false);

    expect(text?.settings).toEqual({ scene: 'Game', item: '' });
    expect(text?.names).toEqual(['bsod.user']);
    expect(sdkTextsOf('t.render(\'{a}\', values)', false)[0]?.names).toBeNull();
  });
});
