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

import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

// A row of a scrolling flex column must keep its height (2026-12-06, the Pending rewards list: rows with min-h-14
// were squeezed when the list ran out of room, and each row's text ran into the next). A flex item without an
// explicit minimum keeps min-height:auto and never shrinks below its content; min-h-* or a hidden overflow
// replaces that floor, so such a row needs shrink-0.

const OPEN_TAG = /<([A-Za-z][\w-]*)\b([^>]*?)>/g;

function classOf(attributes: string): string[] {
  return (attributes.match(/\bclass="([^"]*)"/)?.[1] ?? '').split(/\s+/);
}

// The line of every repeated row that sits right inside a scrolling flex column and can be squeezed.
export function squeezableRows(template: string): number[] {
  const tags = [...template.matchAll(OPEN_TAG)];
  const lines: number[] = [];

  tags.slice(0, -1).forEach((tag, index) => {
    const outer = classOf(tag[2] ?? '');
    const scrolls = outer.includes('flex-col') && outer.some((word) => /^overflow-(y-)?auto$/.test(word));
    const next = tags[index + 1]!;
    const between = template.slice(tag.index + tag[0].length, next.index).replace(/<!--[\s\S]*?-->/g, '');

    if (!scrolls || between.trim() !== '' || !/\bv-for=/.test(next[2] ?? '')) return;

    const row = classOf(next[2] ?? '');
    const floorReplaced = row.some((word) => /^(min-h-|overflow-hidden$|overflow-clip$)/.test(word));
    const held = row.includes('shrink-0') || row.includes('flex-none');

    if (floorReplaced && !held) {
      lines.push(template.slice(0, next.index).split('\n').length);
    }
  });

  return lines;
}

const src = join(__dirname, '..');

function vueFiles(folder: string): string[] {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (entry.isDirectory())
      return entry.name === '__tests__'
        ? []
        : vueFiles(path);

    return entry.name.endsWith('.vue')
      ? [path]
      : [];
  });
}

describe('rows of a scrolling list keep their height', () => {
  it('flags a row with a minimum height and no shrink-0', () => {
    const template = [
      '<ul class="flex min-h-0 flex-1 flex-col overflow-y-auto">',
      '  <li v-for="row in rows" class="flex min-h-14 items-center">{{ row }}</li>',
      '</ul>',
    ].join('\n');

    expect(squeezableRows(template)).toEqual([2]);
    expect(squeezableRows(template.replace('min-h-14', 'min-h-14 shrink-0'))).toEqual([]);
  });

  it('finds none in the dashboard', () => {
    const offenders = vueFiles(src).flatMap((file) =>
      squeezableRows(readFileSync(file, 'utf8')).map((line) => `${relative(src, file)}:${line}`),
    );

    expect(offenders).toEqual([]);
  });
});
