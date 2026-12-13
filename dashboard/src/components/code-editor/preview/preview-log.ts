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

// What the widget did that would reach the bot, one row each (server preview.js describeEntry). The rows keep
// the raw entry; the pane turns it into words at display.
import type { EditorVariables } from '@/composables/useEditorBridge';
import type { JsonObject } from '@/lib/json';
import type { ActionMessage, ClaimMessage, DataMessage, ErrorMessage } from './preview-sdk';

export type FiredEntry = { kind: 'fired'; type: string };

export type LogEntry = FiredEntry | ActionMessage | ClaimMessage | DataMessage | ErrorMessage;

export type LogRow = {
  id: number;
  entry: LogEntry;
};

/** A label key and its values, which the pane translates, or the widget's own words, shown as they are. */
export type LogText =
  | { key: string; values: Record<string, string> } |
  { raw: string };

const PLACEHOLDER = /\{([^{}"]+)\}/g;

// The words the action works with: each `{name}` the widget passed as a variable, filled in.
function filledParams(params: JsonObject | null, variables: EditorVariables): string {
  const json = JSON.stringify(params ?? {});

  return json.replace(PLACEHOLDER, (placeholder, name: string) =>
    Object.hasOwn(variables, name)
      ? JSON.stringify(variables[name]).slice(1, -1)
      : placeholder);
}

function actionText(entry: ActionMessage): LogText {
  const params = filledParams(entry.params, entry.variables);
  const values = { actionType: entry.actionType, params };

  if (!entry.ran)
    return { key: 'previewLogAction', values };

  return entry.errorCode
    ? { key: 'previewLogRanFailed', values: { ...values, code: entry.errorCode } }
    : { key: 'previewLogRan', values };
}

function dataWhat(entry: DataMessage): string {
  return entry.key
    ? `${entry.what} ${entry.key}`
    : entry.what;
}

export function logText(entry: LogEntry): LogText {
  switch (entry.kind) {
    case 'fired':
      return { key: 'previewLogFired', values: { type: entry.type } };
    case 'action':
      return actionText(entry);
    case 'claim':
      return { key: 'previewLogClaim', values: { key: entry.key } };
    case 'data':
      return {
        key: entry.live
          ? 'previewLogDataLive'
          : 'previewLogData',
        values: { what: dataWhat(entry) },
      };
    case 'error':
      return { raw: entry.message };
  }
}
