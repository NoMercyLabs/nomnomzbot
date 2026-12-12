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

// A renamed hub method fails only at run time, and send() swallows the error, so the page just stops
// getting live updates. This reads both sides and fails on any name the server does not have.
const root = resolve(__dirname, '../../../..');
const client = readFileSync(resolve(root, 'dashboard/src/realtime/dashboardHub.ts'), 'utf8');
const server = readFileSync(resolve(root, 'server/src/NomNomzBot.Api/Hubs/DashboardHub.cs'), 'utf8');

const invoked = [...client.matchAll(/send<?[^(]*\(\s*'([A-Za-z]+)'/g)].map((match) => match[1]);
const served = new Set(
  [...server.matchAll(/public\s+(?:async\s+)?Task(?:<[^>]+>)?\s+([A-Za-z]+)\s*\(/g)].map(
    (match) => match[1],
  ),
);

describe('dashboard hub contract', () => {
  it('finds the hub calls it checks', () => {
    expect(invoked).toContain('JoinChannel');
  });

  it('every method the dashboard invokes exists on DashboardHub', () => {
    expect(invoked.filter((name) => !served.has(name))).toEqual([]);
  });
});
