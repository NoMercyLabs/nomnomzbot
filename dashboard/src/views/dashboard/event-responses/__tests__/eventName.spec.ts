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

import { nameOf } from '../components/eventResponseDraft';
import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

// The bot's own event list: every type here gets a row on the page, so every type needs a name.
const catalogPath = resolve(
  process.cwd(),
  '../server/src/NomNomzBot.Application/Commands/Services/EventResponsePresetCatalog.cs',
);
const catalog = readFileSync(catalogPath, 'utf8');
const serverTypes = [...catalog.matchAll(/Preset\(\s*"([A-Za-z0-9_.]+)"/g)].map(
  (match): string => match[1]!,
);

describe('event names', () => {
  it.each([
    ['en', en.dashboard.eventResponses.names],
    ['nl', nl.dashboard.eventResponses.names],
  ])('has its own %s name for every event the bot knows', (_locale, names) => {
    const known = new Set(Object.keys(names));
    const missing = serverTypes.filter((type): boolean => !known.has(type.replace(/\./g, '_')));

    expect(serverTypes.length).toBeGreaterThan(40);
    expect(missing).toEqual([]);
  });
});

describe('nameOf', () => {
  it('reads a Twitch event type in plain words', () => {
    expect(nameOf('channel.subscription.gift')).toBe('Subscription gift');
  });

  it('turns an OBS event type into words with the product name', () => {
    expect(nameOf('obs.CurrentProgramSceneChanged')).toBe('OBS current program scene changed');
    expect(nameOf('obs.RecordStateChanged')).toBe('OBS record state changed');
    expect(nameOf('obs.VendorEvent')).toBe('OBS vendor');
  });

  it('turns a VTube Studio event type into words with the product name', () => {
    expect(nameOf('vts.HotkeyTriggeredEvent')).toBe('VTube Studio hotkey triggered');
    expect(nameOf('vts.ModelClickedEvent')).toBe('VTube Studio model clicked');
  });
});
