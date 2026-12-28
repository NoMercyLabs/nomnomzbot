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

import { AutomationApiError } from "@nomnomzbot/streamdeck-shared";

const NOT_CONNECTED =
  "This plugin is not connected to your bot. Finish the page Connect your Stream Deck in your browser. If you do not see it, restart Stream Deck.";
const TOO_OLD = "Your bot is too old for this key. Update the bot, then open these settings again.";
const NO_ANSWER =
  "The bot did not answer in time. If you pressed the key, the step may still have run, so check before you press again.";
const UNREACHABLE = "The bot could not be reached. Check that it is running, then try again.";

export function problemWords(error: unknown): string {
  if (error instanceof AutomationApiError) {
    const isUnpaired = error.errorCode === "NOT_PAIRED" || error.status === 401;
    return isUnpaired ? NOT_CONNECTED : error.message;
  }
  return error instanceof Error && error.name === "TimeoutError" ? NO_ANSWER : UNREACHABLE;
}

/** A bot from before the step list answers 404 on it. */
export function listProblemWords(error: unknown): string {
  return error instanceof AutomationApiError && error.status === 404 ? TOO_OLD : problemWords(error);
}

/** The cause for the log: never the message, which may repeat what the streamer typed. */
export function logCause(error: unknown): string {
  if (error instanceof AutomationApiError) return error.errorCode ?? `status ${error.status}`;
  return error instanceof Error ? error.name : "unknown error";
}
