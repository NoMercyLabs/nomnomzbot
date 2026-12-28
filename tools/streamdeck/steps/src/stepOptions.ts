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
import type { JsonObject, JsonValue } from "@elgato/utils";
import {
  AutomationApiError,
  automationClient,
  type StepOptionPage,
  type StepOptionPayload,
} from "@nomnomzbot/streamdeck-shared";
import { logCause, problemWords } from "./problemWords.js";
import type { FormControl } from "./stepForm.js";

export const PAGE_SIZE = 25;

/** What the settings page asks: a page of a list, or with `value` the name of one saved id. */
export interface OptionsRequest extends JsonObject {
  type: "listOptions";
  field: string;
  /** Comes back in the answer, so the page can ignore an answer to an older search. */
  ticket: number;
  search: string;
  page: number;
  value?: string;
  controls: FormControl[];
  values: JsonObject;
}

export interface OptionsAnswer extends JsonObject {
  type: "options";
  field: string;
  ticket: number;
  value?: string;
  items: StepOptionPayload[];
  total: number;
  hasMore: boolean;
  notice: string | null;
  /** The bot has no pick lists, so the field is typed in. */
  isOldBot: boolean;
}

/** The names of the picked ids, kept beside them so they show when the bot is away. */
export type PickedNames = Record<string, string>;

function isFilled(value: JsonValue | undefined): value is string {
  return typeof value === "string" && value !== "" && !value.includes("{");
}

/** The other choices of the step, such as the server of a channel list. */
export function contextOf(
  controls: FormControl[],
  values: JsonObject,
  field: string,
): Record<string, string> {
  const others = controls.filter(
    (control) => control.name !== field && (control.kind === "pick" || control.kind === "choice"),
  );
  const filled = others.flatMap((control) => {
    const value = values[control.name];
    return isFilled(value) ? [[control.name, value] as const] : [];
  });
  return Object.fromEntries(filled);
}

function pageFor(request: OptionsRequest, optionsFrom: string): Promise<StepOptionPage> {
  const { field, search, page, value, controls, values } = request;
  const context = contextOf(controls, values, field);
  const narrow = value === undefined ? { search, page, pageSize: PAGE_SIZE } : { value };
  return automationClient.getStepOptions(optionsFrom, { ...narrow, context });
}

function answerOf(request: OptionsRequest, more: Partial<OptionsAnswer>): OptionsAnswer {
  const { field, ticket, value } = request;
  return {
    type: "options",
    field,
    ticket,
    ...(value === undefined ? {} : { value }),
    items: [],
    total: 0,
    hasMore: false,
    notice: null,
    isOldBot: false,
    ...more,
  };
}

export async function answerOptions(request: OptionsRequest): Promise<OptionsAnswer> {
  const control = request.controls.find((entry) => entry.name === request.field);
  if (!control?.optionsFrom) return answerOf(request, { isOldBot: true });

  try {
    const list = await pageFor(request, control.optionsFrom);
    if (!list.sourceAvailable) {
      const notice = list.unavailableReason ?? "This list is not available right now.";
      return answerOf(request, { notice });
    }
    return answerOf(request, {
      items: list.items,
      total: list.totalCount,
      hasMore: request.page * PAGE_SIZE < list.totalCount,
    });
  } catch (error) {
    if (error instanceof AutomationApiError && error.status === 404) {
      return answerOf(request, { isOldBot: true });
    }
    streamDeck.logger.warn(`The list for ${request.field} did not load: ${logCause(error)}`);
    return answerOf(request, { notice: problemWords(error) });
  }
}

async function nameOf(
  control: FormControl,
  controls: FormControl[],
  values: JsonObject,
): Promise<string | undefined> {
  const value = values[control.name];
  if (!control.optionsFrom || !isFilled(value)) return undefined;
  const context = contextOf(controls, values, control.name);
  const list = await automationClient.getStepOptions(control.optionsFrom, { value, context });
  return list.items.find((item) => item.value === value)?.label;
}

/** The names the bot can give now for picked ids that have none yet. */
export async function missingNames(
  controls: FormControl[],
  values: JsonObject,
  names: PickedNames,
): Promise<PickedNames> {
  const unnamed = controls.filter((control) => control.kind === "pick" && !names[control.name]);
  const found: PickedNames = {};
  for (const control of unnamed) {
    try {
      const name = await nameOf(control, controls, values);
      if (name) found[control.name] = name;
    } catch (error) {
      streamDeck.logger.warn(`The name for ${control.name} did not load: ${logCause(error)}`);
    }
  }
  return found;
}

/** The words on the key: the picked names, one on each line. */
export function titleOf(controls: FormControl[], names: PickedNames): string | undefined {
  const picked = controls.flatMap((control) => names[control.name] ?? []);
  return picked.length === 0 ? undefined : picked.join("\n");
}
