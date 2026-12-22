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
import { channelPath, get, list, minutesAgo, one } from './shape';

// What the code editor reads when a visitor opens a script or a widget's code from a live example.
const scriptSource = `// Picks the lucky number of the day and tells chat.
// The first word after the command sets the highest number, or 100.
const highest: number = Number(bot.args[0]) || 100;
const lucky: number = NomNomz.random.int(1, highest);

NomNomz.api.chat.send(\`Today's lucky number is \${lucky}. Guess it in chat!\`);
`;

const scriptProject = {
  files: { 'main.ts': scriptSource },
  manifest: {
    entry: 'main.ts',
    kind: 'script',
    framework: 'none',
    dependencies: [],
  },
} as const;

// The names the editor completes: what a script may call, and the chat it was started from.
const sdkTypes = `declare const bot: {
  readonly args: readonly string[];
  readonly user: string;
};

declare const NomNomz: {
  readonly random: { int(lowest: number, highest: number): number };
  readonly api: { readonly chat: { send(text: string): void } };
};
`;

const versions = [4, 3, 2, 1].map((versionNumber) => ({
  id: `sample-version-${versionNumber}`,
  versionNumber,
  buildStatus: 'succeeded',
  contentHash: `sample${versionNumber}`,
  compiledAt: minutesAgo(60 * 24 * (5 - versionNumber)),
  createdAt: minutesAgo(60 * 24 * (5 - versionNumber)),
}));

// The saved versions of the opened script, newest first.
function scriptVersions(url: URL) {
  const codeScriptId = url.pathname.split('/').at(-2) ?? '';

  return list([4, 3, 2, 1].map((version) => ({
    id: `${codeScriptId}-version-${version}`,
    codeScriptId,
    version,
    sourceCode: scriptSource,
    compiledHash: `sample${version}`,
    validationStatus: 'valid',
    validationErrors: [],
    declaredCapabilities: ['chat:write'],
    publishedAt: minutesAgo(60 * 24 * (5 - version)),
    createdAt: minutesAgo(60 * 24 * (5 - version)),
  })));
}

const scriptNames = [
  'Welcome the raiders',
  'Lucky number of the day',
  'Coffee break timer',
  'Clip of the week',
  'Chat quiz helpers',
];

// A pick list the pipeline editor offers: the value a step saves, and the name a person reads.
const scriptOptions = {
  sourceAvailable: true,
  items: scriptNames.map((label, index) => ({
    value: `sample-script-${index}`,
    label,
    state: 0,
  })),
  totalCount: scriptNames.length,
} as const;

export const codeEditorReplies: FakeReply[] = [
  get(`${channelPath}/widgets/*/versions`, list(versions)),
  {
    method: 'GET',
    path: '/api/v1/sdk/types.d.ts',
    body: () => sdkTypes,
  },
  get('/api/v1/code-scripts/*/project', one(scriptProject)),
  get('/api/v1/code-scripts/*/versions', scriptVersions),
  get('/api/v1/pipelines/options/script', one(scriptOptions)),
];
