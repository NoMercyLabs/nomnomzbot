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

import { QueryClient, VueQueryPlugin, type VueQueryPluginOptions } from '@tanstack/vue-query';

import { clientFlagsKey } from '@/api/clientFlags';

type QueryPlugin = [typeof VueQueryPlugin, VueQueryPluginOptions];

// The query client for a mounted piece that reads the bot, such as the navigation with its client flags. For a
// named channel the bot has already answered that no flag is on, so the test sends no request.
export function queryPlugin(channelId?: string) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false, staleTime: Number.POSITIVE_INFINITY },
    },
  });

  if (channelId !== undefined) {
    queryClient.setQueryData(clientFlagsKey(channelId), []);
  }

  return [VueQueryPlugin, { queryClient }] as const satisfies QueryPlugin;
}
