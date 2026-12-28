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

import type { LocalizedTextPayload } from "@nomnomzbot/streamdeck-shared";
import dashboardWords from "../../../../dashboard/src/i18n/schema/en.json";

// The bot sends the key of a text, not the text. The words are the dashboard's own, bundled at build time; a step
// that is newer than this plugin gets a name made from its key.

type WordTree = { [key: string]: string | WordTree };

const words: WordTree = dashboardWords;

function wordAt(key: string): string | undefined {
  let node: string | WordTree | undefined = words;
  for (const part of key.split(".")) {
    if (typeof node !== "object" || !Object.hasOwn(node, part)) return undefined;
    node = node[part];
  }
  // The dashboard's translator writes a literal brace as {'{'}.
  return typeof node === "string" ? node.replace(/\{'([^']*)'\}/g, "$1") : undefined;
}

/** "send_message" -> "Send message". */
function readable(key: string): string {
  const spaced = key.replace(/([a-z0-9])([A-Z])/g, "$1 $2").replace(/[_.:-]+/g, " ").trim().toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}

export function textOf(text: LocalizedTextPayload | null | undefined): string {
  if (!text) return "";
  return text.text ?? wordAt(text.key) ?? "";
}

export function categoryName(category: LocalizedTextPayload): string {
  return textOf(category) || readable(category.key.split(".").at(-1) ?? "");
}

export function stepName(type: string): string {
  return wordAt(`pipelineBlock.${type}`) ?? readable(type);
}

export function fieldLabel(name: string): string {
  return wordAt(`pipelineField.${name}`) ?? readable(name);
}

export function optionLabel(option: string): string {
  return wordAt(`pipelineOption.${option}`) ?? readable(option);
}
