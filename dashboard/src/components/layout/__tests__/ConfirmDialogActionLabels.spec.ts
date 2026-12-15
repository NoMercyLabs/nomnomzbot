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

type Messages = { [key: string]: string | Messages };

const sources = import.meta.glob<string>('/src/**/*.vue', {
  query: '?raw',
  import: 'default',
  eager: true,
});
const catalogs = import.meta.glob<Messages>('/src/**/i18n/en.json', {
  import: 'default',
  eager: true,
});

const dutchCatalogs = import.meta.glob<Messages>('/src/**/i18n/nl.json', {
  import: 'default',
  eager: true,
});

const genericLabels = new Set<string>(['ok', 'yes', 'confirm', 'continue']);
const genericDutchLabels = new Set<string>(['ok', 'ja', 'bevestig', 'bevestigen', 'doorgaan', 'verder']);
const dialogAction = /<(?:ConfirmDialog|FormDialog)\b[^>]*?:action="\$?t\('([^']+)'/g;

function resolve(key: string, source: Record<string, Messages> = catalogs): string | undefined {
  for (const catalog of Object.values(source)) {
    let node: string | Messages | undefined = catalog;

    for (const part of key.split('.')) {
      node = typeof node === 'object'
        ? node[part]
        : undefined;
    }

    if (typeof node === 'string')
      return node;
  }

  return undefined;
}

describe('dialog action labels', () => {
  it('finds the static action keys that dialogs use', () => {
    const keys = Object.values(sources).flatMap((source) =>
      [...source.matchAll(dialogAction)].map((match) => match[1] as string),
    );

    expect(keys.length).toBeGreaterThan(10);
  });

  it('never resolves a ConfirmDialog action to OK, Yes, Confirm or Continue', () => {
    const generic: string[] = [];

    for (const [path, source] of Object.entries(sources)) {
      for (const match of source.matchAll(dialogAction)) {
        const key = match[1] as string;
        const label = resolve(key);

        if (label !== undefined && genericLabels.has(label.trim().toLowerCase())) {
          generic.push(`${path}: ${key} = "${label}"`);
        }
      }
    }

    expect(generic).toEqual([]);
  });

  it('never resolves a ConfirmDialog action to a bare Dutch OK, Ja, Bevestigen or Doorgaan', () => {
    const generic: string[] = [];

    for (const [path, source] of Object.entries(sources)) {
      for (const match of source.matchAll(dialogAction)) {
        const key = match[1] as string;
        const label = resolve(key, dutchCatalogs);

        if (label !== undefined && genericDutchLabels.has(label.trim().toLowerCase())) {
          generic.push(`${path}: ${key} = "${label}"`);
        }
      }
    }

    expect(generic).toEqual([]);
  });

  it('keeps the feature flag label a verb plus an object in both languages', () => {
    expect(resolve('dashboard.admin.featureFlags.confirm')).toBe('Save flag change');
    expect(resolve('dashboard.admin.featureFlags.confirm', dutchCatalogs)).toBe('Vlagwijziging opslaan');
  });

  it('keeps the review and tier labels specific', () => {
    expect(resolve('dashboard.admin.trustSafety.review.confirm')).toBe('Keep action');
    expect(resolve('dashboard.admin.billing.tiers.continue')).toBe('Review changes');
    expect(resolve('dashboard.admin.billing.channel.confirm')).toBe('Apply grant');
  });
});
