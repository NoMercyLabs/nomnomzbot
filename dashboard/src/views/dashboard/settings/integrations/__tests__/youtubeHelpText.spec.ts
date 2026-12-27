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

import analyticsEn from '@/views/dashboard/analytics/i18n/en.json';
import analyticsNl from '@/views/dashboard/analytics/i18n/nl.json';
import peopleEn from '@/views/dashboard/people/i18n/en.json';
import peopleNl from '@/views/dashboard/people/i18n/nl.json';

import en from '../i18n/en.json';
import nl from '../i18n/nl.json';

// The YouTube help texts send the person to a button on the Integrations page: it must be the one it shows.
describe('the help for a YouTube permission', () => {
  it.each([
    ['members, en', peopleEn, en],
    ['members, nl', peopleNl, nl],
    ['analytics, en', analyticsEn, en],
    ['analytics, nl', analyticsNl, nl],
  ] as const)('%s names the reconnect button', (_name, words, integrations) => {
    const help = JSON.stringify(words).match(/"not_allowed":"((?:[^"\\]|\\.)*)"/u)?.[1];

    expect(help).toContain(integrations.dashboard.settings.integrations.reconnect);
  });
});
