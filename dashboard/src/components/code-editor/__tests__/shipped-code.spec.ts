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

// The code the bot hands to a streamer opens without one warning: every starter and every system widget, held to
// the same strict rules as the code editor. Stoney 2026-12-08: "how does the template have syntax issues?"
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

import { describe, expect, it } from 'vitest';

import {
  LIBRARY_STARTER_SOURCE,
  STARTER_SOURCE,
} from '@/views/dashboard/scripts/components/starterSource';

import { lint } from '../../../../vite-plugins/strict-lint/strict-lint.js';

const WIDGETS = resolve(process.cwd(), '../server/src/NomNomzBot.Infrastructure/Content/Widgets');

function filesIn(folder: string): [string, string][] {
  return readdirSync(join(WIDGETS, folder))
    .map((name) => [`${folder}/${name}`, readFileSync(join(WIDGETS, folder, name), 'utf8')]);
}

// The rules read scripts, so of a page only its script is checked, without the page's own indent.
function scriptOf(page: string): string {
  const script = /<script>\n([\s\S]*?)\n\s*<\/script>/.exec(page)?.[1] ?? '';

  return `${script.replaceAll(/^ {6}/gm, '')}\n`;
}

const SHIPPED = [
  filesIn('Starters'),
  filesIn('Assets'),
  [['script.ts', STARTER_SOURCE], ['library.ts', LIBRARY_STARTER_SOURCE]],
].flat() as [string, string][];

describe('the code the bot hands out', () => {
  it('is all here', () => {
    expect(SHIPPED.filter(([name]) => name.startsWith('Starters/'))).toHaveLength(4);
    expect(SHIPPED.filter(([name]) => name.startsWith('Assets/')).length).toBeGreaterThanOrEqual(25);
  });

  it.each(SHIPPED)('%s follows the strict rules', (name, source) => {
    const isPage = name.endsWith('.html');
    const code = isPage
      ? scriptOf(source)
      : source;
    const path = isPage
      ? name.replace('.html', '.js')
      : name;

    expect(code.trim()).not.toBe('');

    expect(lint(code, path).map(({ line, message, ruleId }) => `${line}: ${message} (${ruleId})`))
      .toEqual([]);
  });
});
