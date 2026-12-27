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

import { computed, toValue, type MaybeRefOrGetter, type Ref } from 'vue';

import { useChannelAccess } from '@/api/access';
import { useObsBridge, useObsConnection, useObsConnectionStatus, useObsProbe } from '@/api/obs';

import { bridgeHealth, connectionHealth, type Health, type ObsConnectionSummary } from './obsHealth';

type Read = {
  isError: Ref<boolean>;
  // 0 until the first answer.
  dataUpdatedAt: Ref<number>;
};

// The OBS link as every page tells it: what is saved, whether OBS answers, and the bridge.
// The configuration and the bridge need obs:config:read; status and probe need obs:scene:read.
export function useObsLink(channelId: MaybeRefOrGetter<string | null>) {
  const access = useChannelAccess(channelId);
  const canConfig = computed<boolean>(() => access.can('obs:config:read'));
  const canScene = computed<boolean>(() => access.can('obs:scene:read'));
  const configChannelId = computed<string | null>(() =>
    canConfig.value
      ? toValue(channelId)
      : null,
  );

  const connection = useObsConnection(configChannelId);
  const bridge = useObsBridge(configChannelId);
  const status = useObsConnectionStatus(channelId);
  const summary = computed<ObsConnectionSummary | null | undefined>(
    () => connection.data.value ?? status.data.value,
  );
  const enabled = computed<boolean>(() => summary.value?.isEnabled === true);
  const probing = computed<boolean>(() => enabled.value && canScene.value);
  const probe = useObsProbe(channelId, probing);

  const answers = computed<boolean>(() => probe.data.value?.connected === true);
  const notAnswering = computed<boolean>(
    () =>
      enabled.value &&
      (probe.data.value?.connected === false || (probe.isError.value && !probe.data.value)),
  );

  // The first read is still under way, so there is nothing true to say yet.
  const pending = computed<boolean>(
    () => summary.value === undefined || (probing.value && probe.isPending.value),
  );

  const link = computed<Health>(() => connectionHealth(summary.value, notAnswering.value));
  const bridgeFact = computed<Health | null>(() =>
    canConfig.value
      ? bridgeHealth(summary.value, bridge.data.value)
      : null,
  );
  const bridgeCount = computed<number>(() => Number(bridge.data.value?.instanceCount ?? 0));

  // The age of the oldest answer still shown after its read failed; null while every read succeeds.
  const staleSince = computed<number | null>(() => {
    const reads: readonly Read[] = [connection, status, bridge, probe];
    const readAt = reads
      .filter((read) => read.isError.value && read.dataUpdatedAt.value > 0)
      .map((read) => read.dataUpdatedAt.value);

    return readAt.length > 0
      ? Math.min(...readAt)
      : null;
  });

  function retry(): void {
    void status.refetch();

    if (canConfig.value) {
      void connection.refetch();
      void bridge.refetch();
    }

    if (probing.value) {
      void probe.refetch();
    }
  }

  return {
    connection,
    bridge,
    summary,
    enabled,
    answers,
    notAnswering,
    pending,
    link,
    bridgeFact,
    bridgeCount,
    staleSince,
    retry,
  } as const;
}
