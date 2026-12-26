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

import { expect, it, vi } from "vitest";
import streamDeck from "@elgato/streamdeck";
import { setDeviceFlowStatus } from "../src/deviceFlowState.js";
import { showPairingStatus } from "../src/pairingStatus.js";

it("tells the property inspector once per change, however often it was opened", async () => {
  const sent: unknown[] = [];
  vi.spyOn(streamDeck.settings, "getGlobalSettings").mockResolvedValue({});
  vi.spyOn(streamDeck.ui, "sendToPropertyInspector").mockImplementation((payload) => {
    sent.push(payload);
    return Promise.resolve();
  });
  for (let i = 0; i < 5; i++) await showPairingStatus();
  expect(sent).toHaveLength(5);
  sent.length = 0;

  setDeviceFlowStatus({ paired: true, verificationUri: null, tokenExpiresAt: "2027-01-01", lastError: null });

  expect(sent).toEqual([
    { type: "pairingStatus", paired: true, verificationUri: null, tokenExpiresAt: "2027-01-01", lastError: null },
  ]);
});
