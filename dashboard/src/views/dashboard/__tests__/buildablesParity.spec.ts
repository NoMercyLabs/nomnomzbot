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

// S-BUILDABLES-PARITY (Stoney, 2026-10-22: "i want all user buildables to behave the same and have the same
// tooling"). One table, read from the view sources: each buildable has a New dialog, a Delete, an On/Off
// switch, Duplicate and a Test run. A tool a buildable cannot have carries its reason; a tool it lacks and
// should have is a named gap, so closing the gap makes this spec ask for the table to change.
const sources = import.meta.glob<string>(
  [
    '../{commands,timers,overlays,scripts,channel-points,event-responses,voice-triggers}/**/*.vue',
  ],
  {
    query: '?raw',
    import: 'default',
    eager: true,
  },
);

type Tool = 'new' | 'delete' | 'switch' | 'duplicate' | 'testRun';

const markers = {
  new: /New[A-Za-z]*Dialog|RewardCreateDialog/,
  delete: /confirm-delete|ConfirmDialog|@confirm=/,
  switch: /LabeledSwitch|<Switch/,
  duplicate: /uplicate/,
  testRun: /PipelineDryRunButton|EventResponseTestButton|ScriptTestCard|TestRunInput/,
} as const satisfies Record<Tool, RegExp>;

type Row = {
  folders: string[];
  // A tool the buildable cannot have, with why.
  notApplicable?: Partial<Record<Tool, string>>;
  // A tool the buildable should have and does not yet.
  gaps?: Tool[];
};

const table = {
  commands: { folders: ['commands'] },
  timers: { folders: ['timers/components/Timer', 'timers/components/NewTimer', 'timers/TimersView'] },
  chatTriggers: { folders: ['timers/components/ChatTrigger', 'timers/components/NewChatTrigger'] },
  overlays: { folders: ['overlays'], notApplicable: { testRun: 'the overlay preview is its test' } },
  scripts: { folders: ['scripts'] },
  rewards: { folders: ['channel-points'], gaps: ['testRun'] },
  eventResponses: {
    folders: ['event-responses'],
    notApplicable: {
      new: 'a fixed set: one response per event type',
      delete: 'a fixed set: Reset takes the place of Delete',
      duplicate: 'a fixed set: one response per event type',
    },
  },
  voiceTriggers: {
    folders: ['voice-triggers'],
    notApplicable: { testRun: 'a voice trigger counts a heard word and runs no action' },
  },
} as const satisfies Record<string, Row>;

function textOf(folders: readonly string[]): string {
  return Object.entries(sources)
    .filter(([path]) => folders.some((folder) => path.startsWith(`../${folder}`)))
    .map(([, text]) => text)
    .join('\n');
}

const tools = Object.keys(markers) as Tool[];

describe('buildables parity', () => {
  for (const [name, row] of Object.entries(table) as [string, Row][]) {
    it(`${name}: every tool is present, not applicable with a reason, or a named gap`, () => {
      const text = textOf(row.folders);
      const missing = tools.filter(
        (tool) => !markers[tool].test(text) && row.notApplicable?.[tool] === undefined,
      );

      expect(missing).toEqual(row.gaps ?? []);
    });
  }

  it('lists the dry-run tool on every pipeline-backed buildable', () => {
    const commands = textOf(['commands']);
    const timers = textOf(['timers']);

    expect(commands).toContain('PipelineDryRunButton');
    expect(timers.match(/<PipelineDryRunButton/g)).toHaveLength(2);
  });
});
