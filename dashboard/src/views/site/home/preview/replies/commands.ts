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
import { channelPath, fixture, get, list, minutesAgo } from './shape';

type CustomCommand = {
  name: string;
  description: string;
  response: string;
  uses: number;
  cooldown: number;
  // The bot also reads the reply aloud.
  isSpoken?: boolean;
};

// What a streamer adds on top of a fresh install. A fresh install holds none, so these are sample commands: their
// names are free (no built-in or preset uses them) and their replies use only helpers the server lists.
export const sampleCustomCommands = [
  {
    name: 'narrator',
    description: 'A nature documentary about one viewer.',
    response: 'Here we see {target.name} in the wild. After {target.messages} messages, {target.subject} still {target.verb:has|have} no idea what the code does.',
    uses: 128,
    cooldown: 10,
    isSpoken: true,
  },
  {
    name: 'project',
    description: 'What is being built on stream.',
    response: '{channel} is building: {stream.title}. Live for {stream.uptime}.',
    uses: 140,
    cooldown: 30,
  },
  {
    name: 'trial',
    description: 'Put a viewer on trial.',
    response: 'The court finds {target.name} {random.number.100}% guilty. Evidence: "{target.randommessage}"',
    uses: 93,
    cooldown: 15,
    isSpoken: true,
  },
  {
    name: 'bonk',
    description: 'Bonk someone and count it.',
    response: '{user.name} bonks {target.name}! Bonks so far: {count.bonks}',
    uses: 314,
    cooldown: 5,
  },
  {
    name: 'excuse',
    description: 'Why it does not work yet.',
    response: '{channel} says: {list.pick.excuses}',
    uses: 77,
    cooldown: 5,
    isSpoken: true,
  },
  {
    name: 'roast',
    description: 'A friendly roast from the bot.',
    response: '{target.name}, {list.pick.roasts}',
    uses: 143,
    cooldown: 10,
    isSpoken: true,
  },
] as const satisfies readonly CustomCommand[];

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
  // The template field offers each pick list as a {list.pick.<name>} helper.
  get('/api/v1/picklists', list([
    {
      id: 'pl-1',
      name: 'hype-lines',
      description: null,
      items: ['Let\'s go!', 'Hype train incoming!'],
      createdAt: minutesAgo(4320),
      updatedAt: minutesAgo(4320),
    },
  ])),
];
