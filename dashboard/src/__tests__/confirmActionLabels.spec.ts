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

// The red button of a ConfirmDialog names the action (a verb plus its object), never a bare OK, Yes,
// Confirm or Continue. This scans every <ConfirmDialog :action="..."> in the app, resolves each literal
// i18n key against the merged English files, and fails on a vague label. An action built at run time
// (a template key, a helper call, a prop) has no literal key and is skipped.
const src = join(__dirname, '..');
const vagueLabels = ['ok', 'yes', 'confirm', 'continue'] as const satisfies readonly string[];

type Messages = { [key: string]: string | Messages };

function files(folder: string, suffix: string): string[] {
  return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
    const path = join(folder, entry.name);

    if (entry.isDirectory())
      return entry.name === '__tests__' || entry.name === 'node_modules'
        ? []
        : files(path, suffix);

    return path.endsWith(suffix)
      ? [path]
      : [];
  });
}

function merge(target: Messages, source: Messages): void {
  Object.entries(source).forEach(([key, value]) => {
    const existing = target[key];

    if (typeof value === 'string') {
      target[key] = value;

      return;
    }

    const branch: Messages = typeof existing === 'object'
      ? existing
      : {};

    target[key] = branch;
    merge(branch, value);
  });
}

function englishMessages(): Map<string, string> {
  const merged: Messages = {};

  files(src, 'en.json')
    .filter((path) => !path.includes(`${join('i18n', 'schema')}`))
    .forEach((path) => merge(merged, JSON.parse(readFileSync(path, 'utf8')) as Messages));

  const flat = new Map<string, string>();
  const walk = (node: Messages, prefix: string): void => {
    Object.entries(node).forEach(([key, value]) => {
      if (typeof value === 'string')
        flat.set(`${prefix}${key}`, value);
      else
        walk(value, `${prefix}${key}.`);
    });
  };

  walk(merged, '');

  return flat;
}

function isVague(label: string): boolean {
  const bare: string = label.trim().replace(/[.!?…]+$/, '').toLowerCase();

  return vagueLabels.some((word) => word === bare);
}

function actionKeys(text: string): string[] {
  return Array.from(text.matchAll(/<ConfirmDialog\b[^>]*?>/gs)).flatMap((tag) => {
    const binding: string | undefined = /\s:action="([^"]*)"/s.exec(tag[0])?.[1];

    return binding === undefined
      ? []
      : Array.from(binding.matchAll(/'([\w.]+\.[\w.]+)'/g)).map((literal) => literal[1] ?? '');
  });
}

describe('confirm button labels', () => {
  it('spots a bare OK, Yes, Confirm or Continue and accepts a verb plus an object', () => {
    expect(['OK', 'yes', 'Confirm.', ' Continue '].every(isVague)).toBe(true);
    expect(['Change tier', 'Replay events', 'Confirm and save'].some(isVague)).toBe(false);
  });

  it('reads the literal action keys out of a ConfirmDialog tag', () => {
    const tag = `<ConfirmDialog\n  :action="wanted ? t('a.on') : t('a.off')"\n  :title="t('a.title')"\n/>`;

    expect(actionKeys(tag)).toEqual(['a.on', 'a.off']);
  });

  it('has no vague action label on any ConfirmDialog', () => {
    const messages: Map<string, string> = englishMessages();
    const resolved: { path: string; key: string; label: string }[] = files(src, '.vue').flatMap((path) =>
      actionKeys(readFileSync(path, 'utf8')).flatMap((key) => {
        const label: string | undefined = messages.get(key);

        return label === undefined
          ? []
          : [{ path: relative(src, path).replace(/\\/g, '/'), key, label }];
      }),
    );

    expect(resolved.length).toBeGreaterThan(40);
    expect(resolved.filter((entry) => isVague(entry.label))).toEqual([]);
  });
});
