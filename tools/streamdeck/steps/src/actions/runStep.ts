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
  type DidReceiveSettingsEvent,
  type KeyDownEvent,
  type SendToPluginEvent,
  type WillAppearEvent,
} from "@elgato/streamdeck";
import type { JsonObject } from "@elgato/utils";
import { automationClient } from "@nomnomzbot/streamdeck-shared";
import { listProblemWords, logCause, problemWords } from "../problemWords.js";
import { missingLabels, paramsOf } from "../stepForm.js";
import { groupSteps, listNotice, type StepChoice } from "../stepList.js";
import {
  answerOptions,
  missingNames,
  titleOf,
  type OptionsRequest,
  type PickedNames,
} from "../stepOptions.js";

export interface RunStepSettings extends JsonObject {
  step?: StepChoice;
  values?: JsonObject;
  names?: PickedNames;
}

interface ListStepsRequest extends JsonObject {
  type: "listSteps";
  chosen?: string;
}

type SettingsRequest = ListStepsRequest | OptionsRequest;

const NO_REASON = "The step failed. Your bot gave no reason.";

/** Runs the chosen step. Returns why it did not run or failed; null when it is done or running. */
async function runChosenStep({ step, values = {} }: RunStepSettings): Promise<string | null> {
  if (!step) return "Choose a step for this key first.";
  const missing = missingLabels(step.controls, values);
  if (missing.length > 0) return `Fill in first: ${missing.join(", ")}.`;

  try {
    const run = await automationClient.runStep(step.type, paramsOf(step.controls, values));
    return run.outcome === "failed" ? (run.reason ?? NO_REASON) : null;
  } catch (error) {
    streamDeck.logger.warn(`The step ${step.type} did not run: ${logCause(error)}`);
    return problemWords(error);
  }
}

/** Writes the picked names on the key; a title the streamer typed in Stream Deck stays. */
function showNames(
  key: WillAppearEvent<RunStepSettings>["action"],
  { step, names = {} }: RunStepSettings,
): Promise<void> {
  // The plugin runs on keys only; a dial takes no empty title.
  return key.isKey() ? key.setTitle(titleOf(step?.controls ?? [], names)) : Promise.resolve();
}

@action({ UUID: "bot.nomnomzbot.streamdeck.steps.run-step" })
export class RunStepAction extends SingletonAction<RunStepSettings> {
  private readonly pressing = new Set<string>();
  private readonly problems = new Map<string, string>();

  /** A key saved without its names, by an older plugin or while the bot was away, gets them. */
  override async onWillAppear(ev: WillAppearEvent<RunStepSettings>): Promise<void> {
    const settings = ev.payload.settings;
    await showNames(ev.action, settings);
    const { step, values = {}, names = {} } = settings;
    if (!step) return;

    const found = await missingNames(step.controls, values, names);
    if (Object.keys(found).length === 0) return;
    const named = { ...settings, names: { ...names, ...found } };
    await ev.action.setSettings(named);
    await showNames(ev.action, named);
  }

  override async onDidReceiveSettings(
    ev: DidReceiveSettingsEvent<RunStepSettings>,
  ): Promise<void> {
    await showNames(ev.action, ev.payload.settings);
  }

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

  override async onSendToPlugin(
    ev: SendToPluginEvent<SettingsRequest, RunStepSettings>,
  ): Promise<void> {
    const request = ev.payload;
    if (request.type === "listOptions") {
      await streamDeck.ui.sendToPropertyInspector(await answerOptions(request));
      return;
    }
    if (request.type !== "listSteps") return;

    const problem = this.problems.get(ev.action.id) ?? null;
    try {
      const groups = groupSteps(await automationClient.getSteps());
      const notice = listNotice(groups, request.chosen);
      await streamDeck.ui.sendToPropertyInspector({ type: "steps", groups, notice, problem });
    } catch (error) {
      const notice = listProblemWords(error);
      await streamDeck.ui.sendToPropertyInspector({ type: "steps", groups: [], notice, problem });
    }
  }
}
