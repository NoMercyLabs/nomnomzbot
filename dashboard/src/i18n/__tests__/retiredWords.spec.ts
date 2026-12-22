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

// A retired word is a name the product no longer uses in front of people.
// Each entry holds the pattern that finds it and the plain words that replace it.
export const retiredWords = [
  {
    term: 'Pick list',
    pattern: /\bpick[ -]?lists?\b/i,
    replacement: 'Random Responses',
  },
  {
    term: 'Permit',
    pattern: /\bpermits?\b/i,
    replacement: 'Individual permissions',
  },
] as const satisfies readonly {
  term: string;
  pattern: RegExp;
  replacement: string;
}[];

// A value may keep a retired word only when it is listed here as "file::key.path".
export const allowedRetiredValues = [
  // The chat command a moderator types is "!permit": the user never reads it as a word of ours.
  '/src/i18n/schema/en.json::builtin.reply.permit.grantedsongrequest.description',
  '/src/views/site/features/i18n/en.json::site.features.groups.mods.features.permits.text',
] as const satisfies readonly string[];

// English words files only: the shared one, the schema one and each page's own.
const files: Record<string, unknown> = import.meta.glob(
  ['/src/i18n/locales/en.json', '/src/i18n/schema/en.json', '/src/views/**/i18n/en.json'],
  {
    eager: true,
    import: 'default',
  },
);

function collectValues(node: unknown, path: string, out: [string, string][]): [string, string][] {
  if (typeof node === 'string') {
    out.push([path, node]);
  } else if (node && typeof node === 'object') {
    for (const [key, value] of Object.entries(node)) {
      collectValues(value, path
        ? `${path}.${key}`
        : key, out);
    }
  }

  return out;
}

// Only the value is checked: a key name may still carry the old word.
export function findRetiredWords(source: Record<string, unknown>): string[] {
  const problems: string[] = [];
  const allowed = new Set<string>(allowedRetiredValues);

  for (const [file, content] of Object.entries(source)) {
    for (const [key, value] of collectValues(content, '', [])) {
      if (allowed.has(`${file}::${key}`)) {
        continue;
      }

      for (const word of retiredWords) {
        if (word.pattern.test(value)) {
          problems.push(`${file} key "${key}" says "${word.term}": write "${word.replacement}" instead. Value: ${value}`);
        }
      }
    }
  }

  return problems;
}

describe('retired words', () => {
  it('finds the shared and the page words files', () => {
    expect(Object.keys(files)).toContain('/src/i18n/locales/en.json');
    expect(Object.keys(files).length).toBeGreaterThan(5);
  });

  it('keeps every retired word out of the English strings', () => {
    expect(findRetiredWords(files)).toEqual([]);
  });

  it('names the file, the key and the replacement when a value says a retired word', () => {
    const problems = findRetiredWords({ '/x/en.json': { page: { title: 'Open the Pick list' } } });

    expect(problems).toHaveLength(1);
    expect(problems[0]).toContain('/x/en.json');
    expect(problems[0]).toContain('page.title');
    expect(problems[0]).toContain('Random Responses');
  });

  it('lets a key name carry a retired word and a value follow the allowlist', () => {
    expect(findRetiredWords({ '/x/en.json': { pick_list: 'Random Responses', permits: 'Individual permissions' } })).toEqual([]);
  });
});
