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
import { channelPath, get, list } from './shape';

const exampleValues = {
  age: '2 years, 3 months',
  user: 'daisy_plays',
  target: 'toast_goblin',
  prefix: '!',
  'whitelist.level': 'vip',
  'massban.count': '37',
} as const;

type Variable = keyof typeof exampleValues;

type Slot = {
  slot: string;
  variables: readonly Variable[];
  friendly: string;
  informative: string;
};

type Group = {
  builtinKey: string;
  commandKeys: readonly string[];
  slots: readonly Slot[];
};

// The reply slots of the built-in commands the sample opens, with the server's own friendly and informative
// lines (ToneTemplateCatalog*.cs); the channel picked the friendly tone. The mass-ban lines have one formal text.
const groups = [
  {
    builtinKey: 'followage',
    commandKeys: ['followage'],
    slots: [
      {
        slot: 'age',
        variables: ['age', 'user'],
        friendly: 'You\'ve been following for {age} — thank you for sticking around!',
        informative: 'You have been following for {age}!',
      },
      {
        slot: 'notfollowing',
        variables: ['user'],
        friendly: 'You\'re not following yet — hit that follow button whenever you like!',
        informative: 'You are not following!',
      },
      {
        slot: 'twitchunavailable',
        variables: ['user'],
        friendly: 'Twitch didn\'t answer just now — mind trying again in a moment?',
        informative: 'Twitch did not answer just now — try again in a moment.',
      },
    ],
  },
  {
    builtinKey: 'lurk',
    commandKeys: ['lurk', 'unlurk'],
    slots: [
      {
        slot: 'lurking',
        variables: ['user'],
        friendly: '@{user} is lurking now — thanks for still being here!',
        informative: '@{user} is now lurking. Enjoy the stream!',
      },
      {
        slot: 'notlurking',
        variables: ['user'],
        friendly: '@{user} is back! Great to see you again!',
        informative: '@{user} is no longer lurking. Welcome back!',
      },
      {
        slot: 'accountunresolved',
        variables: ['user'],
        friendly: '@{user} I couldn\'t find your account there — mind trying again?',
        informative: '@{user} your account could not be resolved.',
      },
    ],
  },
  {
    builtinKey: 'whitelist',
    commandKeys: ['whitelist'],
    slots: [
      {
        slot: 'usage',
        variables: [],
        friendly: 'To whitelist someone, type !whitelist @user subscriber/vip/moderator.',
        informative: 'Usage: !whitelist @user subscriber/vip/moderator',
      },
      {
        slot: 'notallowed',
        variables: [],
        friendly: 'Sorry, only the broadcaster can use !whitelist.',
        informative: 'Only the broadcaster can use !whitelist.',
      },
      {
        slot: 'invalidlevel',
        variables: ['whitelist.level'],
        friendly: 'I don\'t know the level "{whitelist.level}". Pick subscriber, vip or moderator!',
        informative: 'Invalid level "{whitelist.level}". Valid levels: subscriber, vip, moderator',
      },
      {
        slot: 'targetnotfound',
        variables: ['user'],
        friendly: 'I couldn\'t find "{user}" on Twitch. Check the name!',
        informative: 'User "{user}" not found on Twitch.',
      },
      {
        slot: 'granted',
        variables: ['user', 'whitelist.level'],
        friendly: '@{user} now has {whitelist.level} level access!',
        informative: '@{user} has been granted {whitelist.level} level access.',
      },
      {
        slot: 'failed',
        variables: [],
        friendly: 'Sorry, I couldn\'t save that whitelist. Please try again.',
        informative: 'The whitelist could not be saved.',
      },
    ],
  },
  {
    builtinKey: 'allow',
    commandKeys: ['allow'],
    slots: [
      {
        slot: 'usage',
        variables: ['prefix'],
        friendly: 'Usage: {prefix}allow massban',
        informative: 'Usage: {prefix}allow massban',
      },
      {
        slot: 'nothingpending',
        variables: [],
        friendly: 'There is no mass ban waiting for approval in this channel.',
        informative: 'There is no mass ban waiting for approval in this channel.',
      },
      {
        slot: 'approved',
        variables: ['massban.count'],
        friendly: 'Approved. {massban.count} accounts will be restricted now.',
        informative: 'Approved. {massban.count} accounts will be restricted now.',
      },
    ],
  },
] as const satisfies readonly Group[];

function variable(name: Variable) {
  return {
    name,
    description: { key: `builtin.reply.var.${name.replaceAll('.', '_')}` },
    sampleValue: exampleValues[name],
  } as const satisfies object;
}

function reply(builtinKey: string, slot: Slot): object {
  return {
    builtinKey,
    slot: slot.slot,
    label: { key: `builtin.reply.${builtinKey}.${slot.slot}.label` },
    description: { key: `builtin.reply.${builtinKey}.${slot.slot}.description` },
    effectiveTemplate: slot.friendly,
    source: 'tone',
    defaultTemplate: slot.informative,
    toneVariations: [slot.friendly],
    variables: slot.variables.map(variable),
    isOverridden: false,
    isLocked: false,
  };
}

const replyGroups = groups.map((group) => ({
  builtinKey: group.builtinKey,
  commandKeys: group.commandKeys,
  replies: group.slots.map((slot) => reply(group.builtinKey, slot)),
}));

export const builtinReplyReplies: FakeReply[] = [
  get(`${channelPath}/builtins/replies`, list(replyGroups)),
];
