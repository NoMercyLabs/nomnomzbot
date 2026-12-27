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

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

import { describe, expect, it } from 'vitest';

import en from '../i18n/en.json';
import nl from '../i18n/nl.json';
import { limitedResources } from '../limitedResources';

const registryPath = resolve(
  process.cwd(),
  '../server/src/NomNomzBot.Application/Contracts/Billing/LimitedResourceRegistry.cs',
);
const registry = readFileSync(registryPath, 'utf8');
const declared = [...registry.matchAll(/new\(\s*"([a-z_]+)"/gu)].map((match) => match[1]);

describe('the limits an admin can override', () => {
  it('are exactly the limits the bot enforces', () => {
    expect(declared.length).toBeGreaterThan(0);
    expect([...limitedResources].sort()).toEqual([...declared].sort());
  });

  it.each([['en', en], ['nl', nl]] as const)('all have a name in %s', (_, words) => {
    const { names } = words.dashboard.settings.resourceLimits.limits;

    expect(limitedResources.filter((key) => !(key in names))).toEqual([]);
  });
});
