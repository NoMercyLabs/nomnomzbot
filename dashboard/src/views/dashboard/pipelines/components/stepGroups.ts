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

// The actions of the bot's catalog by category, each group and its rows sorted by name. The step palette and
// the player button editor list actions the same way.
import type { Component } from 'vue';

import type { PipelineActionDescriptor } from '@/api/pipelines';
import type { TextOf } from '@/composables/useLocalizedText';
import { byText } from '@/lib/order';

import { actionIcon } from './stepIcons';
import { actionTitle, type Words } from './stepWords';

// A row explains its step (about) and knows the everyday words a person may search it by (words).
export type ActionRow = {
  type: string;
  title: string;
  about: string;
  words: string[];
};

export type ActionGroup = {
  key: string;
  heading: string;
  icon: Component;
  rows: ActionRow[];
};

// The "/" key opens the step search, as it does every list search.
export const STEP_SEARCH_KEY = { key: '/', label: 'common.shortcuts.search' } as const;

const byTitle = byText((row: { title: string }) => row.title);

// The search words of a step live in the page words, comma separated, so each language has its own.
function searchWords(type: string, { t, te }: Words): string[] {
  const key = `dashboard.pipelines.workbench.palette.words.${type}`;

  if (!te(key))
    return [];

  return t(key).split(',').map((word) =>
    word.trim());
}

function actionRow(action: PipelineActionDescriptor, words: Words & { text: TextOf }) {
  return {
    type: action.type,
    title: actionTitle(action.type, words),
    about: words.text(action.description, ''),
    words: searchWords(action.type, words),
  } as const satisfies ActionRow;
}

export function actionGroups(
  actions: PipelineActionDescriptor[],
  words: Words & { text: TextOf },
): ActionGroup[] {
  const found = new Map<string, ActionGroup>();

  for (const action of actions) {
    const key = action.category.key;
    const group = found.get(key) ?? {
      key,
      heading: words.text(action.category, key),
      icon: actionIcon(key),
      rows: [],
    };

    group.rows.push(actionRow(action, words));
    found.set(key, group);
  }

  return [...found.values()]
    .map((group) =>
      ({ ...group, rows: group.rows.sort(byTitle) }))
    .sort(byText((group: ActionGroup) => group.heading));
}

// How well a row answers a search: the whole title or one of its own words wins, a title that starts with it
// comes next, then a word or title that holds it, then its description or category. 0 is no match.
export function searchRank(row: ActionRow, heading: string, search: string): number {
  const asked = search.trim().toLocaleLowerCase();
  const title = row.title.toLocaleLowerCase();
  const words = row.words.map((word) =>
    word.toLocaleLowerCase());
  const rest = `${row.about} ${heading}`.toLocaleLowerCase();

  if (asked === '')
    return 0;

  if (title === asked || words.includes(asked))
    return 5;

  if (title.startsWith(asked))
    return 4;

  if (words.some((word) =>
    word.startsWith(asked)))
    return 3;

  const holds = (text: string): boolean =>
    text.includes(asked);

  if (holds(title) || words.some(holds))
    return 2;

  return rest.includes(asked)
    ? 1
    : 0;
}

const rankOf = (entry: { rank: number }): number =>
  entry.rank;

const byRank = (left: { rank: number }, right: { rank: number }): number =>
  right.rank - left.rank;

// The groups for a search: inside each group the best match first, and the group with the best match on
// top. The order stays stable, so rows that match equally keep the order the person picked.
export function rankedGroups(groups: ActionGroup[], search: string): ActionGroup[] {
  const ranked = groups.map((group) => {
    const scored = group.rows.map((row) =>
      ({ row, rank: searchRank(row, group.heading, search) }));
    const rows = [...scored]
      .sort(byRank)
      .map((entry) =>
        entry.row);

    return { group: { ...group, rows }, rank: Math.max(0, ...scored.map(rankOf)) };
  });

  return [...ranked]
    .sort(byRank)
    .map((entry) =>
      entry.group);
}
