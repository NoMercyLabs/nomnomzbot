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

// The OBS setups the editor can show: Stoney's live OBS, and three streamers' scene collections as mocks.
import type { ObsFixture } from './obsFixture';

export type SetupId = 'live' | 'kitte' | 'aaoa' | 'jakob';

export const SETUP_IDS = ['live', 'kitte', 'aaoa', 'jakob'] as const satisfies readonly SetupId[];

// The live setup keeps Stoney's own collection for the filters OBS does not send, and as the fallback when OBS
// or the bot cannot answer the live layout.
const LOADERS = {
  live: () => import('../fixtures/stoney.json'),
  kitte: () => import('../fixtures/kitte.json'),
  aaoa: () => import('../fixtures/aaoa.json'),
  jakob: () => import('../fixtures/jakob.json'),
} as const satisfies Record<SetupId, () => Promise<{ default: ObsFixture }>>;

export async function loadFixture(setup: SetupId): Promise<ObsFixture> {
  const module = await LOADERS[setup]();

  return module.default;
}
