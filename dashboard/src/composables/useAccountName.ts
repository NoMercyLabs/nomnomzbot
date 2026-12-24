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

import { useI18n } from 'vue-i18n';

import { ensureWords } from '@/i18n';

const homes = [
  'dashboard.settings.integrations.revokeAll.names',
  'dashboard.supporters.connections.sources',
] as const satisfies readonly string[];

const integrationWords = (locale: string) =>
  import(`../views/dashboard/settings/integrations/i18n/${locale}.json`);
const supporterWords = (locale: string) =>
  import(`../views/dashboard/supporters/i18n/${locale}.json`);

// The names live with two pages; a part of the frame that shows them loads both first.
export async function loadAccountNames(): Promise<void> {
  await Promise.all([ensureWords(integrationWords), ensureWords(supporterWords)]);
}

// The words for one part of the access a channel can hold: a connected account, a bot account, a supporter source.
export function useAccountName(): (id: string) => string {
  const { t, te } = useI18n();

  return (id: string): string => {
    const path = homes.map((home) => `${home}.${id}`).find((key) => te(key));

    return path
      ? t(path)
      : id.replaceAll('_', ' ');
  };
}
