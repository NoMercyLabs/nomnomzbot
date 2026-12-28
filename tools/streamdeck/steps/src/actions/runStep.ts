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

import streamDeck, {
  action,
  SingletonAction,
  type KeyDownEvent,
  type SendToPluginEvent,
} from "@elgato/streamdeck";
import type { JsonObject } from "@elgato/utils";
import { automationClient } from "@nomnomzbot/streamdeck-shared";
import { listProblemWords, logCause, problemWords } from "../problemWords.js";
import { missingLabels, paramsOf } from "../stepForm.js";
import { groupSteps, listNotice, type StepChoice } from "../stepList.js";

export interface RunStepSettings extends JsonObject {
  step?: StepChoice;
  values?: JsonObject;
}

interface ListStepsRequest extends JsonObject {
  type: "listSteps";
  chosen?: string;
}

/** Runs the chosen step. Returns why it did not run, or null when the bot took it. */
async function runChosenStep({ step, values = {} }: RunStepSettings): Promise<string | null> {
  if (!step) return "Choose a step for this key first.";
  const missing = missingLabels(step.controls, values);
  if (missing.length > 0) return `Fill in first: ${missing.join(", ")}.`;

  try {
    await automationClient.runStep(step.type, paramsOf(step.controls, values));
    return null;
  } catch (error) {
    streamDeck.logger.warn(`The step ${step.type} did not run: ${logCause(error)}`);
    return problemWords(error);
  }
}

@action({ UUID: "bot.nomnomzbot.streamdeck.steps.run-step" })
export class RunStepAction extends SingletonAction<RunStepSettings> {
  private readonly pressing = new Set<string>();
  private readonly problems = new Map<string, string>();

  /** One press is one request: a second key-down before the bot has answered is dropped, and nothing retries. */
  override async onKeyDown(ev: KeyDownEvent<RunStepSettings>): Promise<void> {
    const { id } = ev.action;
    if (this.pressing.has(id)) return;
    this.pressing.add(id);
    const problem = await runChosenStep(ev.payload.settings).finally(() => this.pressing.delete(id));

    if (problem === null) {
      this.problems.delete(id);
      await ev.action.showOk();
    } else {
      this.problems.set(id, problem);
      await ev.action.showAlert();
    }
    if (streamDeck.ui.action?.id === id) {
      await streamDeck.ui.sendToPropertyInspector({ type: "pressed", problem });
    }
  }

  override async onSendToPlugin(ev: SendToPluginEvent<ListStepsRequest, RunStepSettings>): Promise<void> {
    if (ev.payload.type !== "listSteps") return;
    const problem = this.problems.get(ev.action.id) ?? null;
    try {
      const groups = groupSteps(await automationClient.getSteps());
      const notice = listNotice(groups, ev.payload.chosen);
      await streamDeck.ui.sendToPropertyInspector({ type: "steps", groups, notice, problem });
    } catch (error) {
      const notice = listProblemWords(error);
      await streamDeck.ui.sendToPropertyInspector({ type: "steps", groups: [], notice, problem });
    }
  }
}
