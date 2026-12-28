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

// The words come from the glossary in .claude/docs/design/PRODUCT-ALIGNMENT.md.

export interface VisibleText {
  file: string;
  key: string;
  value: string;
}

interface RetiredWord {
  term: string;
  pattern: RegExp;
  replacement: string;
}

const createdThings = [
  'chat filter',
  'command',
  'feed',
  'giveaway',
  'jar',
  'leaderboard',
  'pipeline',
  'quote',
  'random response',
  'reward',
  'script',
  'sound clip',
  'timer',
  'trigger',
  'webhook',
].join('|');

const createdThingsDutch = [
  'beloning',
  'chatfilter',
  'commando',
  'feed',
  'geluidsclip',
  'giveaway',
  'klassement',
  'pipeline',
  'pot',
  'quote',
  'script',
  'timer',
  'trigger',
  'webhook',
  'willekeurig antwoord',
].join('|');

// A row, a step or a source in OBS is still added: only a thing you create from nothing is listed.
// "Add giveaway codes" puts codes in a giveaway that exists, so it stays "add".
const addAsCreate = new RegExp(
  `\\badd(?:ing)? (?:(?:a|an|another|your|new|first) )*(?:${createdThings})s?\\b(?! codes)`,
  'i',
);

const addAsCreateDutch = new RegExp(
  `\\b(?:${createdThingsDutch})(?:'?s)? (?:toe te voegen|toevoegen)\\b`,
  'i',
);

// People type !permit and !quote add, so the bot's replies in the server code use these words.
export const typedCommandWords = [
  {
    term: 'Permit',
    pattern: /\bpermits?\b/i,
    replacement: 'Individual permission',
  },
  {
    term: 'Add (a thing you create)',
    pattern: addAsCreate,
    replacement: 'Create',
  },
  {
    term: 'Toevoegen (a thing you create)',
    pattern: addAsCreateDutch,
    replacement: 'Maken',
  },
] as const satisfies readonly RetiredWord[];

export const retiredWords = [
  {
    term: 'Pick list',
    pattern: /\bpick[ -]?lists?\b|\bkeuzelijst(?:en)?\b/i,
    replacement: 'Random response',
  },
  {
    term: 'Chatter',
    pattern: /\bchatters?\b/i,
    replacement: 'Viewer',
  },
  {
    term: 'Add, change',
    pattern: /\badd, change\b/i,
    replacement: 'Create, change',
  },
  {
    term: 'Toevoegen, wijzigen',
    pattern: /\btoevoegen(?:,| en) wijzigen\b/i,
    replacement: 'Maken, wijzigen',
  },
  {
    term: 'Sibling channel',
    pattern: /\b(?:sibling|platform) channels?\b/i,
    replacement: 'Platform connection',
  },
  {
    term: 'Reaction chain',
    pattern: /\breaction chains?\b|\balert configs?\b|\bautomatic reactions?\b/i,
    replacement: 'Event response',
  },
  {
    term: 'Health alert',
    pattern: /\bhealth alerts?\b/i,
    replacement: 'Health signal',
  },
  {
    term: 'Ops alert',
    pattern: /\bops alerts?\b/i,
    replacement: 'Ops notification',
  },
  {
    term: 'Host page',
    pattern: /\bhost pages?\b/i,
    replacement: 'Overlay',
  },
  {
    term: 'System widget',
    pattern: /\bsystem widgets?\b/i,
    replacement: 'System surface',
  },
  {
    term: 'Gate 2',
    pattern: /\bgate [12]\b/i,
    replacement: 'Gate-2',
  },
  {
    term: 'Plane C',
    pattern: /\bplane c\b/i,
    replacement: 'Plane-C',
  },
  {
    term: 'Reply message command',
    pattern: /\b(?:reply message|threaded) commands?\b/i,
    replacement: 'Reply command',
  },
] as const satisfies readonly RetiredWord[];

// {random.chatter}, !permit and platform.chatters.stream are names people type, not words of ours.
const machineNames = /\{[^}]*\}|!\w+|\w+(?:[.:]\w+)+/g;

export function findRetiredWords(
  texts: readonly VisibleText[],
  words: readonly RetiredWord[],
): string[] {
  return texts.flatMap(({ file, key, value }) => {
    const spoken = value.replace(machineNames, ' ');

    return words
      .filter((word) => word.pattern.test(spoken))
      .map((word) =>
        `${file} "${key}" says "${word.term}": write "${word.replacement}" instead. Value: ${value}`);
  });
}
