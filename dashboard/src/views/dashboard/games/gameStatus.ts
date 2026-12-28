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

import type { Composer } from 'vue-i18n';

import type { GameCatalogEntry, GameSession } from '@/api/games';
import type { StatusTone } from '@/components/layout/StatusBadge.vue';
import { humanize } from '@/lib/text';

// The name in the reader's language; a game without one shows the bot's name for it, or its key as words.
export function gameName(
  { t, te }: Pick<Composer, 't' | 'te'>,
  catalog: readonly GameCatalogEntry[] | undefined,
  gameType: string,
): string {
  const key = `dashboard.games.names.${gameType}`;

  if (te(key))
    return t(key);

  const listed = catalog?.find((entry) => entry.gameKey === gameType);

  return listed?.displayName ?? humanize(gameType);
}

// A settled game keeps the chat names of its winners in its outcome; older games have none.
export function winnerNames(session: GameSession): string[] {
  const stored = session.outcome?.winnerNames;

  return Array.isArray(stored)
    ? stored.filter((name) => typeof name === 'string')
    : [];
}

// A lobby or a running game reads live, a game that ended normally reads ok, a canceled one reads off.
export function sessionTone(status: string): StatusTone {
  const normalized = status.toLowerCase();

  if (normalized === 'lobby' || normalized === 'running' || normalized === 'active')
    return 'live';

  if (normalized === 'resolved' || normalized === 'completed')
    return 'ok';

  return 'off';
}
