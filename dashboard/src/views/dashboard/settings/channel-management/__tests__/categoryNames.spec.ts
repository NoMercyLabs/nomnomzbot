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

const server = resolve(process.cwd(), '../server/src');
const read = (path: string): string => readFileSync(resolve(server, path), 'utf8');

const keysFile = read('NomNomzBot.Application/Common/Consequences/BlastRadiusDto.cs');
const values = new Map(
  [...keysFile.matchAll(/const string (\w+)\s*=\s*"([^"]+)"/gu)].map((match) => [match[1], match[2]]),
);

// Every kind the delete preview and the reset preview can count, as the bot's own code names them.
const counted = [
  'NomNomzBot.Infrastructure/Identity/ChannelDeletePreviewService.cs',
  'NomNomzBot.Infrastructure/Identity/ChannelBlastRadiusSources.cs',
  'NomNomzBot.Infrastructure/Identity/ChannelResetScope.cs',
].flatMap((path) => [...read(path).matchAll(/BlastRadiusCategoryKeys\.(\w+)/gu)].map((match) => match[1]));

const categories = [...new Set(counted)].map((name) =>
  (values.get(name) ?? name ?? '').replace('blast_radius_category_', ''));
const effects = [...values.values()]
  .filter((value) => value?.startsWith('channel_external_'))
  .map((value) => value?.replace('channel_external_', '') ?? '');

describe.each([['en', en], ['nl', nl]] as const)('the delete and reset previews in %s', (_, words) => {
  const names = words.dashboard.settings.channelManagement.delete;

  it('name every kind the bot counts', () => {
    expect(categories.length).toBeGreaterThan(10);
    expect(categories.filter((key) => !(key in names.category))).toEqual([]);
  });

  it('name everything that stops outside the bot', () => {
    expect(effects.length).toBeGreaterThan(4);
    expect(effects.filter((key) => !(key in names.external))).toEqual([]);
  });
});
