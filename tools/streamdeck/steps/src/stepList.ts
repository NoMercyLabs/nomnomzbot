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

import type { JsonObject } from "@elgato/utils";
import type { StepPayload } from "@nomnomzbot/streamdeck-shared";
import { formOf, type FormControl } from "./stepForm.js";
import { categoryName, stepName, textOf } from "./stepWords.js";

/** A step as the settings of the key show and keep it. */
export interface StepChoice extends JsonObject {
  type: string;
  name: string;
  description: string;
  controls: FormControl[];
}

export interface StepGroup extends JsonObject {
  name: string;
  steps: StepChoice[];
}

const WHERE_TO_ALLOW =
  "In the dashboard, open Settings, then API and devices, and add steps to the key of this Stream Deck.";

function byName(left: { name: string }, right: { name: string }): number {
  return left.name.localeCompare(right.name, "en");
}

/** The steps by category, categories and steps both in alphabetical order. */
export function groupSteps(steps: StepPayload[]): StepGroup[] {
  const groups = new Map<string, StepChoice[]>();
  for (const step of steps) {
    const category = categoryName(step.category);
    const choice: StepChoice = {
      type: step.type,
      name: stepName(step.type),
      description: textOf(step.description),
      controls: formOf(step.fields),
    };
    groups.set(category, [...(groups.get(category) ?? []), choice]);
  }
  return [...groups].map(([name, choices]) => ({ name, steps: choices.sort(byName) })).sort(byName);
}

/** What the streamer has to know about the list, or null when all is well. */
export function listNotice(groups: StepGroup[], chosenType: string | undefined): string | null {
  if (groups.length === 0) return `Your bot allows no steps for this Stream Deck yet. ${WHERE_TO_ALLOW}`;
  const isAllowed = groups.some((group) => group.steps.some((step) => step.type === chosenType));
  if (chosenType === undefined || isAllowed) return null;
  return `This Stream Deck may no longer run "${stepName(chosenType)}". Choose another step, or allow it again. ${WHERE_TO_ALLOW}`;
}
