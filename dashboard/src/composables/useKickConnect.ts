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

import { useQueryClient } from '@tanstack/vue-query';
import type { Ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { toast } from 'vue-sonner';

import { botStatusKey } from '@/api/home';
import { useConnectProvider } from '@/api/integrations';
import { errorText } from '@/lib/errors';

import { useConnectWindow } from './useConnectWindow';
import { useCurrentChannel } from './useCurrentChannel';
import { useKickChannel } from './useKickChannel';

// The streamer's own Kick sign-in, or the sign-in of their Kick bot.
export type KickAccount = 'kick' | 'kick_bot';

export type KickConnect = {
  start: (account: KickAccount) => Promise<void>;
  pending: Ref<boolean>;
};

// Signs a Kick account in, in its own window, on the channel that is open. When the window closes, the bot setup of
// the Kick channel is read again.
export function useKickConnect() {
  const { t } = useI18n();
  const queries = useQueryClient();
  const { channelId } = useCurrentChannel();
  const kick = useKickChannel();
  const connect = useConnectProvider(channelId);
  const openWindow = useConnectWindow(channelId, () => {
    void queries.invalidateQueries({ queryKey: botStatusKey(kick.value?.channelId ?? null) });
  });

  async function start(account: KickAccount): Promise<void> {
    try {
      openWindow(await connect.mutateAsync({ provider: account }));
    } catch (error) {
      toast.error(errorText(error, t));
    }
  }

  return { start, pending: connect.isPending } as const satisfies KickConnect;
}
