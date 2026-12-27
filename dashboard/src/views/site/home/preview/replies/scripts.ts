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

import type { FakeReply } from '../fakeApi';
import { get, list, minutesAgo, one } from './shape';

type Script = {
  name: string;
  description: string;
  kind: string;
  isEnabled: boolean;
  currentVersion: number;
  validation: string;
  lastRanMinutesAgo: number | null;
  lastRuntimeError: string | null;
};

const scripts = [
  {
    name: 'Welcome the raiders',
    description: 'Thanks a raiding channel and shouts out their last game.',
    kind: 'script',
    isEnabled: true,
    currentVersion: 4,
    validation: 'valid',
    lastRanMinutesAgo: 95,
    lastRuntimeError: null,
  },
  {
    name: 'Lucky number of the day',
    description: 'Picks a number for chat once a day and pays out the closest guess.',
    kind: 'script',
    isEnabled: true,
    currentVersion: 2,
    validation: 'valid',
    lastRanMinutesAgo: 380,
    lastRuntimeError: null,
  },
  {
    name: 'Coffee break timer',
    description: 'Counts down a break and tells chat when the stream is back.',
    kind: 'script',
    isEnabled: true,
    currentVersion: 7,
    validation: 'valid',
    lastRanMinutesAgo: 25,
    lastRuntimeError: null,
  },
  {
    name: 'Clip of the week',
    description: 'Finds the most watched clip of the week and posts it in chat.',
    kind: 'script',
    isEnabled: false,
    currentVersion: 1,
    validation: 'pending',
    lastRanMinutesAgo: null,
    lastRuntimeError: null,
  },
  {
    name: 'Chat quiz helpers',
    description: 'Shared helpers that the quiz scripts use to score answers.',
    kind: 'library',
    isEnabled: true,
    currentVersion: 3,
    validation: 'valid',
    lastRanMinutesAgo: null,
    lastRuntimeError: null,
  },
] as const satisfies readonly Script[];

function summary(script: Script, index: number) {
  return {
    id: `sample-script-${index}`,
    name: script.name,
    description: script.description,
    isEnabled: script.isEnabled,
    currentVersion: script.currentVersion,
    currentValidationStatus: script.validation,
    lastRuntimeError: script.lastRuntimeError,
    lastRanAt: script.lastRanMinutesAgo === null
      ? null
      : minutesAgo(script.lastRanMinutesAgo),
    createdAt: minutesAgo(60 * 24 * (30 - index)),
    updatedAt: minutesAgo(60 * 24 * (6 - index)),
    kind: script.kind,
  } as const satisfies object;
}

// The code of an opened script. It uses only what the starter code of a new script uses.
const source = `// Picks the lucky number of the day and tells chat.
// The first word after the command sets the highest number, or 100.
const highest: number = Number(bot.args[0]) || 100;
const lucky: number = NomNomz.random.int(1, highest);

NomNomz.api.chat.send(\`Today's lucky number is \${lucky}. Guess it in chat!\`);
`;

function detail(url: URL) {
  const id = url.pathname.split('/').at(-1) ?? '';
  const index = Math.max(0, scripts.findIndex((_, at) => id === `sample-script-${at}`));
  const script = scripts[index] ?? scripts[0];
  const made = minutesAgo(60 * 24 * (6 - index));

  return {
    id,
    name: script.name,
    description: script.description,
    isEnabled: script.isEnabled,
    language: 'typescript',
    currentVersionId: `${id}-version`,
    currentVersion: {
      id: `${id}-version`,
      codeScriptId: id,
      version: script.currentVersion,
      sourceCode: source,
      compiledHash: 'sample',
      validationStatus: script.validation,
      validationErrors: [],
      declaredCapabilities: ['chat:write'],
      publishedAt: made,
      createdAt: made,
    },
    createdAt: minutesAgo(60 * 24 * (30 - index)),
    updatedAt: made,
    settingsFields: [],
    settingsValues: {},
    kind: script.kind,
  } as const satisfies object;
}

// What uses the opened script: one command runs it.
const blast = {
  categories: [{
    categoryKey: 'blast_radius_category_commands',
    count: 1,
    sample: ['!lucky'],
  }],
  isMinimum: false,
  totalReferences: 1,
} as const;

// The recent events a script can be tested with.
const testTriggers = [{
  id: 'sample-trigger-0',
  responseKey: '!lucky',
  userDisplayName: 'pixel_moth',
  variables: { user: 'pixel_moth' },
}] as const;

const summaries = scripts.map(summary);

export const scriptReplies: FakeReply[] = [
  get('/api/v1/code-scripts', list(summaries)),
  get('/api/v1/code-scripts/plan', one({ includesScripts: true })),
  get('/api/v1/code-scripts/test-triggers', one(testTriggers)),
  get('/api/v1/code-scripts/*/blast-radius', one(blast)),
  get('/api/v1/code-scripts/*', (url) =>
    one(detail(url))),
];
