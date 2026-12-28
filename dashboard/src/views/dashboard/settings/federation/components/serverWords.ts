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

import { ApiError } from '@/api/errors';
import type { FederationServer } from '@/api/federationPeers';
import { claimError, errorText } from '@/lib/errors';

const base = 'dashboard.settings.federation.servers.error';

// The server texts of these codes speak of handshakes and origins, so the page has its own words. A wrong, late
// or used code is one code on purpose: a guesser must not learn which of the three it is.
const connectErrors = new Map<string, string>([
  ['HANDSHAKE_CODE_INVALID', `${base}.code`],
  ['VALIDATION_FAILED', `${base}.pair`],
  ['EGRESS_NOT_ALLOWED', `${base}.pair`],
  ['PEER_BLOCKED', `${base}.blocked`],
  ['ALREADY_EXISTS', `${base}.keyClash`],
  ['NOT_FOUND', `${base}.unavailable`],
  ['SERVICE_UNAVAILABLE', `${base}.unavailable`],
  ['UPSTREAM_ERROR', `${base}.unavailable`],
]);

export function connectErrorText(error: Error, t: (key: string) => string): string {
  const key = error instanceof ApiError
    ? connectErrors.get(error.serverCode ?? '')
    : undefined;

  if (key === undefined)
    return errorText(error, t);

  claimError(error);

  return t(key);
}

// A server without a name shows its address, else its ID.
export function serverName(server: FederationServer): string {
  return server.displayName || server.baseUrl || server.instanceId;
}
