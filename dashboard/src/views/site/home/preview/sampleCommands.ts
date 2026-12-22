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

export type CustomCommand = {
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
// On their own here, so the home page's command screen can show them without the captured pages' data.
export const sampleCustomCommands = [
  // The commands nearly every channel has, whatever it streams (Stoney, 2026-12-22: "the chat commands should be
  // generic, like that every bot has, and not specifically my commands").
  {
    name: 'socials',
    description: 'Where else to find the channel.',
    response: 'Follow {channel} on YouTube, Instagram and Bluesky. The links are in the panels under the stream.',
    uses: 412,
    cooldown: 30,
  },
  {
    name: 'so',
    description: 'Shout out another streamer.',
    response: 'Go give {target.name} a follow! You find them at {target.link}',
    uses: 268,
    cooldown: 5,
    isSpoken: true,
  },
  {
    name: 'deaths',
    description: 'Count every death this stream.',
    response: '{channel} has died {count.deaths} times so far.',
    uses: 314,
    cooldown: 5,
  },
  {
    name: 'love',
    description: 'How much love is there between two viewers.',
    response: 'There is {random.number.100}% love between {user.name} and {target.name}.',
    uses: 143,
    cooldown: 10,
  },
  {
    name: 'schedule',
    description: 'When the channel is live.',
    response: '{channel} is live every Tuesday, Thursday and Saturday at 7 PM.',
    uses: 187,
    cooldown: 30,
  },
  {
    name: 'hello',
    description: 'Welcome a viewer.',
    response: 'Welcome in, {user.name}! Grab a seat and say hi.',
    uses: 96,
    cooldown: 10,
    isSpoken: true,
  },
] as const satisfies readonly CustomCommand[];
