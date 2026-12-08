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

import strict from '@nomercy-entertainment/strict-typescript';
import { Linter } from 'eslint';
import { describe, expect, it } from 'vitest';

const sources = import.meta.glob<string>(
  '../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Assets/*.vue',
  {
    query: '?raw',
    import: 'default',
    eager: true,
  },
);

const config = [
  ...strict({
    vue: true,
    typeChecked: false,
    vitest: false,
    playwright: false,
    oxlint: false,
  }),
  { files: ['**/*.vue'], rules: { 'vue/multi-word-component-names': 'off' } },
] as Linter.Config[];

function problemsIn(source: string): string[] {
  return new Linter()
    .verify(source, config, 'widget.vue')
    .map((problem) => `${problem.line} ${problem.ruleId} ${problem.message}`);
}

// A widget still to convert joins by itself the moment it declares its settings.
const converted = Object.entries(sources)
  .filter(([, source]) => source.includes('NomNomz.defineSettings('))
  .map(([path, source]) => [path.split('/').at(-1), source] as const);

describe('the system widgets and the strict rules', () => {
  it('finds a planted fault', () => {
    expect(problemsIn('<script setup lang="ts">\nvar a: any = 1\n</script>\n')).not.toEqual([]);
  });

  it.each(converted)('%s has no problem', (_name, source) => {
    expect(problemsIn(source)).toEqual([]);
  });
});
