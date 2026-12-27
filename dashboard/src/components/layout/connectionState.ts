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

import type { ConnectionState } from './ConnectionRow.vue';

// What the server says about one sign-in. connected: it works now. needsReauth: it is saved, but only a new
// sign-in makes it work again. loginOnly: the owner signs in to the dashboard with it, the bot can not use it.
export type SignIn = {
  connected: boolean;
  needsReauth?: boolean;
  loginOnly?: boolean;
};

// A dead sign-in is still in use: it can be renewed and disconnected.
export function isInUse(signIn: SignIn): boolean {
  return signIn.connected || signIn.needsReauth === true;
}

export function connectionState(signIn: SignIn | undefined): ConnectionState {
  if (signIn?.needsReauth)
    return 'attention';

  return signIn?.connected
    ? 'connected'
    : 'disconnected';
}

// The words for a state that says more than Connected or Not connected.
export function connectionReasonKey(signIn: SignIn | undefined): string | undefined {
  if (signIn?.needsReauth)
    return 'common.connection.signInAgain';

  return signIn?.loginOnly
    ? 'common.connection.loginOnly'
    : undefined;
}
