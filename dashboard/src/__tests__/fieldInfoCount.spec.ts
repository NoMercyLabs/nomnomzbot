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
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// A short rule stands as text under its field (FieldDescription), not behind an info icon. This is the number of
// icons left. A page that moves its rules into view lowers it; nothing raises it.
const infoIconsLeft = 120;

const source = join(__dirname, '..');

function infoIcons(): number {
  return readdirSync(source, { recursive: true, encoding: 'utf8' })
    .filter((path) => path.endsWith('.vue'))
    .map((path) => readFileSync(join(source, path), 'utf8'))
    .reduce((total, text) => total + (text.match(/<FieldInfo\b/g)?.length ?? 0), 0);
}

describe('short rules stand under the field', () => {
  it('has no more info icons than are left, and the number follows when one goes away', () => {
    expect(infoIcons()).toBe(infoIconsLeft);
  });
});
