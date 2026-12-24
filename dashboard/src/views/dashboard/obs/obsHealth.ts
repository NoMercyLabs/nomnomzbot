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

import type { ObsBridgeStatus, ObsConnection, ObsConnectionStatus } from '@/api/obs';
import type { Widget } from '@/api/widgets';
import { overlayHealth, type HealthDot } from '@/views/dashboard/overlays/components/overlayHealth';

// The connection as far as the viewer may see it: the status always, the last error only with the configuration.
export type ObsConnectionSummary = ObsConnectionStatus & { lastError?: string | null };

// A state of the OBS page: the dot color and the i18n key (under dashboard.obs) of the words beside it.
export type Health = {
  dot: HealthDot;
  reason: string;
};

// Red beats orange beats green beats the gray "off", so one glance at the header finds a problem.
const SEVERITY = {
  bad: 3,
  warn: 2,
  ok: 1,
  '': 0,
} as const satisfies Record<HealthDot, number>;

export function worstDot(dots: readonly HealthDot[]): HealthDot {
  return dots.reduce<HealthDot>(
    (worst: HealthDot, next) =>
      SEVERITY[next] > SEVERITY[worst]
        ? next
        : worst,
    '',
  );
}

// The saved connection, plus whether OBS answered a live read: switched off is gray, an error red, silent orange.
export function connectionHealth(
  connection: ObsConnectionSummary | null | undefined,
  unreachable: boolean,
): Health {
  if (!connection?.isEnabled)
    return { dot: '', reason: 'connection.off' };

  if (connection.lastError)
    return { dot: 'bad', reason: 'connection.error' };

  return unreachable
    ? { dot: 'warn', reason: 'connection.unreachable' }
    : { dot: 'ok', reason: 'connection.connected' };
}

// The words the hosted bot stores when it does not dial a direct link, because the address is not public.
const ADDRESS_ERROR = /public address/i;

export function addressRefused(
  connection: Pick<ObsConnection, 'mode' | 'isEnabled' | 'lastError'> | null | undefined,
): boolean {
  return connection?.mode === 'direct' &&
    connection.isEnabled &&
    ADDRESS_ERROR.test(connection.lastError ?? '');
}

// Where the OBS link stands for the setup guide. The probe and the status cannot tell a closed server from a wrong
// port (both are a refused socket), so those two share the one state "unreachable" and one fix line.
export type SetupState = 'off' | 'unreachable' | 'password' | 'connected';

export type SetupStep = 'server' | 'password' | 'save' | 'connected';

export const SETUP_STEPS = ['server', 'password', 'save', 'connected'] as const satisfies readonly SetupStep[];

// The words the bot stores when OBS answered but refused the login: the Identify step failed or no password was sent.
const PASSWORD_ERROR = /password|identify/i;

export function setupState(
  connection: Pick<ObsConnectionSummary, 'isEnabled' | 'lastError'>,
  unreachable: boolean,
): SetupState {
  if (!connection.isEnabled)
    return 'off';

  if (connection.lastError)
    return PASSWORD_ERROR.test(connection.lastError)
      ? 'password'
      : 'unreachable';

  return unreachable
    ? 'unreachable'
    : 'connected';
}

// The steps the real state proves are done: OBS answered (so its server is on), the password was accepted, the link
// is saved and switched on, and the link is up.
const DONE_STEPS: Record<SetupState, readonly SetupStep[]> = {
  off: [],
  unreachable: ['save'],
  password: ['server', 'save'],
  connected: SETUP_STEPS,
};

export function doneSteps(state: SetupState): readonly SetupStep[] {
  return DONE_STEPS[state];
}

// The browser-source bridge: orange while no bridge page is open in OBS, or none leads.
export function bridgeHealth(
  connection: ObsConnectionSummary | null | undefined,
  bridge: ObsBridgeStatus | null | undefined,
): Health {
  if (!connection?.isEnabled)
    return { dot: '', reason: 'bridge.off' };

  if (!bridge || Number(bridge.instanceCount) === 0) {
    // In direct mode OBS is driven by its own socket; the bridge page only serves browser sources.
    return connection.mode === 'bridge'
      ? { dot: 'warn', reason: 'bridge.none' }
      : { dot: '', reason: 'bridge.optional' };
  }

  return bridge.hasLeader
    ? { dot: 'ok', reason: 'bridge.leader' }
    : { dot: 'warn', reason: 'bridge.noLeader' };
}

// The header words: the worst finding, named. A connection or bridge finding keeps its own reason; browser
// sources are counted ("2 browser sources are not loaded in OBS"). Equal severity keeps the first, so the link comes first.
export type OverallWords = { key: string; count?: number };

export function overallWords(
  connection: Health,
  bridge: Health,
  bridgeOpen: number,
  widgets: readonly Pick<Widget, 'isEnabled' | 'lastRuntimeError' | 'isAttached'>[],
): OverallWords {
  const failed = widgets.filter((widget) => overlayHealth(widget) === 'bad').length;
  const missing = widgets.filter((widget) => overlayHealth(widget) === 'warn').length;
  const findings: { dot: HealthDot; words: OverallWords }[] = [
    { dot: connection.dot, words: { key: `dashboard.obs.${connection.reason}` } },
    { dot: bridge.dot, words: { key: `dashboard.obs.${bridge.reason}`, count: bridgeOpen } },
    { dot: failed > 0
      ? 'bad'
      : '', words: { key: 'dashboard.obs.overall.sourcesFailed', count: failed } },
    { dot: missing > 0
      ? 'warn'
      : '', words: { key: 'dashboard.obs.overall.sourcesMissing', count: missing } },
  ];

  const worst = findings.reduce((top, next) =>
    SEVERITY[next.dot] > SEVERITY[top.dot]
      ? next
      : top);

  return worst.words;
}

// The i18n key of the words for one browser source: switched off, failed, loaded in OBS or not.
export function sourceReasonKey(
  widget: Pick<Widget, 'isEnabled' | 'lastRuntimeError' | 'isAttached'>,
): string {
  if (!widget.isEnabled)
    return 'dashboard.obs.sources.off';

  if (widget.lastRuntimeError)
    return 'dashboard.obs.sources.failed';

  return widget.isAttached
    ? 'dashboard.obs.sources.loaded'
    : 'dashboard.obs.sources.notLoaded';
}
