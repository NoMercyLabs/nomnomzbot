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

import { lookup, merge } from '@/lib/array';

import type { FakeReply } from '../fakeApi';
import builtins from '../fixtures/builtins.json';
import commandPresets from '../fixtures/command-presets.json';
import commandsCapture from '../fixtures/commands.json';
import helpersCommand from '../fixtures/helpers-command.json';
import helpersEvent from '../fixtures/helpers-event.json';
import helpersTimer from '../fixtures/helpers-timer.json';
import { sampleCustomCommands } from '../sampleCommands';
import { channelPath, fixture, get, list, minutesAgo } from './shape';

// The uses of the commands a fresh install seeds are zero; the sample shows a channel that has used them for weeks.
const sampleUses = {
  hug: 370,
  slap: 109,
  '8ball': 64,
  ping: 24,
  rps: 41,
  compliment: 52,
  raid: 72,
} as const satisfies Record<string, number>;

function usesOf(name: string): number {
  return lookup(sampleUses, name) ?? 0;
}

const captured = fixture(commandsCapture);

const seeded = captured.data.map((command) => ({
  ...command,
  useCount: usesOf(command.name),
}));

const custom = sampleCustomCommands.map((command, index) => ({
  id: `sample-command-${index}`,
  name: command.name,
  tier: 'template',
  minPermissionLevel: 'Everyone',
  isEnabled: true,
  prefixMode: 'Default',
  matchMode: 'StartsWith',
  cooldownSeconds: command.cooldown,
  userCooldownSeconds: 0,
  description: command.description,
  aliases: [],
  useCount: command.uses,
  createdAt: minutesAgo(60 * 24 * (20 - index * 3)),
  templateResponse: command.response,
  templateResponses: [],
  presetKey: null,
  speakWithTts: 'isSpoken' in command,
}));

// Which of the server's three helper lists a page asks for. The pipeline editor asks with the event that starts
// the pipeline (a raid, a follow), so it gets the list of event placeholders.
const helperLists = {
  command: helpersCommand,
  eventResponse: helpersEvent,
  pipeline: helpersEvent,
  timer: helpersTimer,
} as const;

function helpersFor(url: URL) {
  const context = url.searchParams.get('context') ?? 'command';

  return lookup(helperLists, context) ?? helpersCommand;
}

const allCommands = merge(seeded, custom);

export const commandReplies: FakeReply[] = [
  get(`${channelPath}/commands`, list(allCommands)),
  get(`${channelPath}/builtins`, fixture(builtins)),
  get(`${channelPath}/command-presets`, fixture(commandPresets)),
  get('/api/v1/templates/helpers', (url) =>
    helpersFor(url)),
];
