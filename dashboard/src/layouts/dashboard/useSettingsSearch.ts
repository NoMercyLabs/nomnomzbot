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

import { computed, ref, watch } from 'vue';

import { i18n } from '@/i18n';
import { merge } from '@/lib/array';

import { dashboardNav, type NavEntry, type NavGroup } from './navigation';
import { settingsNav } from './settingsNavigation';
import { inLabelOrder, useNavigation, type VisibleGroup } from './useNavigation';

// A settings page that sits in the streamer sidebar (moderation, your data) is still a setting to the person who
// looks for it, so the search finds it too.
const searchedGroups: readonly NavGroup[] = merge(settingsNav, dashboardNav).map((group) => ({
  key: group.key,
  entries: group.entries.filter((entry) =>
    entry.back !== true && entry.opens === undefined && entry.label.startsWith('settingsPages.')),
}));

export const searchedPages: readonly NavEntry[] = searchedGroups.flatMap((group) => group.entries);

// A name matches anywhere, so "filter" finds "Chatfilters". A search word matches from its start only, so "ad"
// does not find "upload". English counts in every language: streamers know many settings by the English word.
function matchesWord(entry: NavEntry, typed: string): boolean {
  return [i18n.global.locale.value, 'en'].some((locale) => {
    const name = i18n.global.t(`frame.nav.${entry.label}`, {}, { locale }).toLowerCase();
    const words = i18n.global.t(`frame.navSearch.${entry.label}`, {}, { locale }).toLowerCase();

    return name.includes(typed) || words.split(/[\s,]+/).some((word) => word.startsWith(typed));
  });
}

// Every typed word has to match, so a second word narrows the list.
export function matchesSearch(entry: NavEntry, query: string): boolean {
  return query
    .toLowerCase()
    .split(/\s+/)
    .filter((typed) => typed !== '')
    .every((typed) => matchesWord(entry, typed));
}

// The search of the settings menu: what is typed, and the pages it leaves as one flat list.
export function useSettingsSearch() {
  const { mode, reachable } = useNavigation();
  const query = ref('');

  const available = computed(() => mode.value === 'settings');
  const searching = computed(() => available.value && query.value.trim() !== '');

  const found = computed<VisibleGroup[]>(() => {
    const entries = reachable(searchedGroups)
      .flatMap((group) => group.entries)
      .filter((entry) => matchesSearch(entry, query.value));

    return entries.length === 0
      ? []
      : [{
          key: 'found',
          entries: inLabelOrder(entries),
          foldable: false,
          open: true,
          holdsOpenPage: false,
        }];
  });

  // Another sidebar has no search field, so a query left behind would come back unseen.
  watch(available, () => {
    query.value = '';
  });

  return {
    query,
    available,
    searching,
    found,
  } as const;
}
