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

import streamDeck from "@elgato/streamdeck";
import { getDeviceFlowStatus, onDeviceFlowStatusChange } from "./deviceFlowState.js";
import { getPairingState } from "./tokenStore.js";

let following = false;

/** Tells the open property inspector whether this plugin is paired, now and on every later change. */
export async function showPairingStatus(): Promise<void> {
  // One listener for the whole process: the property inspector asks again each time it opens.
  if (!following) {
    following = true;
    onDeviceFlowStatusChange(({ paired, tokenExpiresAt, verificationUri, lastError }) =>
      void streamDeck.ui.sendToPropertyInspector({
        type: "pairingStatus",
        paired,
        tokenExpiresAt,
        verificationUri,
        lastError,
      }),
    );
  }

  const state = await getPairingState();
  const flow = getDeviceFlowStatus();
  await streamDeck.ui.sendToPropertyInspector({
    type: "pairingStatus",
    paired: state !== null,
    tokenExpiresAt: state?.tokenExpiresAt ?? null,
    verificationUri: flow.verificationUri,
    lastError: flow.lastError,
  });
}
