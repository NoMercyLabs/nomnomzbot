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

import type { JsonObject, JsonValue } from "@elgato/utils";
import type { StepFieldPayload } from "@nomnomzbot/streamdeck-shared";
import { fieldLabel, optionLabel, textOf } from "./stepWords.js";

/** `lines` is a list with one item per line, `pairs` is one "name: value" per line, `choices` is
 * any number of options, `pick` is one thing from a list the bot holds. */
export type ControlKind =
  | "text"
  | "number"
  | "switch"
  | "choice"
  | "choices"
  | "lines"
  | "pairs"
  | "pick";

export interface FormControl extends JsonObject {
  name: string;
  kind: ControlKind;
  label: string;
  help: string;
  placeholder: string;
  required: boolean;
  options: { value: string; label: string }[];
  /** A pick list only: the name to ask the choices by. */
  optionsFrom?: string;
  /** A pick list only: a template such as `{user}` can be typed instead. */
  templated?: boolean;
}

function kindOf(field: StepFieldPayload): ControlKind {
  const hasOptions = (field.options ?? []).length > 0;
  if (field.repeatable) return hasOptions ? "choices" : "lines";
  if (field.optionsFrom) return "pick";
  switch (field.kind) {
    case "number":
      return "number";
    case "boolean":
      return "switch";
    case "enum":
      return hasOptions ? "choice" : "text";
    case "text_list":
      return "lines";
    case "key_value_map":
      return "pairs";
    default:
      return "text";
  }
}

function controlOf(field: StepFieldPayload): FormControl {
  const control: FormControl = {
    name: field.name,
    kind: kindOf(field),
    label: fieldLabel(field.name),
    help: textOf(field.description),
    placeholder: textOf(field.placeholder),
    required: field.required,
    options: (field.options ?? []).map((value) => ({ value, label: optionLabel(value) })),
  };
  if (control.kind !== "pick" || !field.optionsFrom) return control;
  return { ...control, optionsFrom: field.optionsFrom, templated: field.templated === true };
}

export function formOf(fields: StepFieldPayload[]): FormControl[] {
  return fields.map(controlOf);
}

function isBlank(value: JsonValue): boolean {
  if (Array.isArray(value)) return value.length === 0;
  return value === undefined || value === null || String(value).trim() === "";
}

/** The labels of the required fields that are still empty. */
export function missingLabels(controls: FormControl[], values: JsonObject): string[] {
  return controls
    .filter((control) => control.required && isBlank(values[control.name]))
    .map((control) => control.label);
}

/** What the bot gets: each filled field in the type the step reads. An empty field is left out. */
export function paramsOf(controls: FormControl[], values: JsonObject): JsonObject {
  const filled = controls.filter((control) => !isBlank(values[control.name]));
  return Object.fromEntries(filled.map((control) => [control.name, paramOf(control.kind, values[control.name])]));
}

function paramOf(kind: ControlKind, value: JsonValue): JsonValue {
  switch (kind) {
    case "number":
      return Number(value);
    case "lines":
      return linesOf(value).map(listItem);
    case "pairs":
      return Object.fromEntries(linesOf(value).map(pairOf));
    default:
      return value;
  }
}

function linesOf(value: JsonValue): string[] {
  return String(value)
    .split("\n")
    .map((line) => line.trim())
    .filter((line) => line !== "");
}

/** An OBS request is a whole JSON object on one line; any other line, such as "{user}", stays text. */
function listItem(line: string): JsonValue {
  if (!line.startsWith("{")) return line;
  try {
    const parsed: JsonValue = JSON.parse(line);
    return parsed;
  } catch {
    return line;
  }
}

function pairOf(line: string): [string, string] {
  const colon = line.indexOf(":");
  return colon < 0 ? [line, ""] : [line.slice(0, colon).trim(), line.slice(colon + 1).trim()];
}
