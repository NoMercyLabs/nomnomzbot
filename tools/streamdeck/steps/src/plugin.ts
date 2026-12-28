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
import { automationClient, runDeviceFlowLoop } from "@nomnomzbot/streamdeck-shared";
import { RunStepAction } from "./actions/runStep.js";

const TOKEN_CHECK_INTERVAL_MS = 24 * 60 * 60 * 1000;

/** Open settings ask for the steps again as soon as the bot is connected. */
function onPaired(): void {
  void streamDeck.ui.sendToPropertyInspector({ type: "connected" });
}

streamDeck.logger.setLevel("info");
streamDeck.actions.registerAction(new RunStepAction());

automationClient.onDisconnected(() => {
  streamDeck.logger.warn("Automation token lost — restarting the device pairing flow.");
  void runDeviceFlowLoop(onPaired);
});

void runDeviceFlowLoop(onPaired);

// No live stream: this key shows nothing that changes by itself. A revoked token shows on the next press.
void automationClient.ensureFreshToken();
setInterval(() => void automationClient.ensureFreshToken(), TOKEN_CHECK_INTERVAL_MS);

await streamDeck.connect();
