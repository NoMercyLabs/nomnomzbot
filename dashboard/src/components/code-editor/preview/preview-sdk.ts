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

// The overlay SDK stub the preview frame runs (server Assets/editor/preview-sdk.js, used as is so both editors
// run one stub) and the messages it posts up. A frame message is untrusted, so each one is checked here.
import type { EditorVariables } from '@/composables/useEditorBridge';
import type { JsonObject, JsonValue } from '@/lib/json';

export type ConsoleMessage = {
  kind: 'console';
  level: string;
  text: string;
  stack: string;
  at: number;
};

export type HostActionMessage = {
  kind: 'previewAction';
  requestId: string;
  actionType: string;
  params: JsonObject | null;
  variables: EditorVariables;
};

export type ActionMessage = {
  kind: 'action';
  actionType: string;
  params: JsonObject | null;
  variables: EditorVariables;
  ran: boolean;
  errorCode: string | null;
};

export type ErrorMessage = {
  kind: 'error';
  message: string;
  stack: string;
};

export type ClaimMessage = { kind: 'claim'; key: string };

export type DataMessage = {
  kind: 'data';
  what: string;
  key: string | null;
};

/** The events the running widget listens to; `*` when it listens to every event. */
export type SubscriptionsMessage = { kind: 'subscriptions'; events: string[] };

export type FrameMessage =
  | ConsoleMessage |
  SubscriptionsMessage |
  HostActionMessage |
  ActionMessage |
  ErrorMessage |
  ClaimMessage |
  DataMessage;

let sdk: Promise<string> | null = null;

// The live SDK's look script needs these two names around it. It styles the page at once, before the widget runs.
function lookScript(look: string): string {
  return [
    '(function () {',
    'var params = new URLSearchParams("");',
    'var currentSettings = window.WIDGET_SETTINGS;',
    look,
    'window.__nnzApplyLook = applyTheme;',
    'applyTheme(currentSettings);',
    '})();',
  ].join('\n');
}

async function readPreviewSdk(): Promise<string> {
  const [settingsValues, projectFiles, look, stub] = await Promise.all([
    import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/settings-values.js?raw'),
    import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Html/project-files.js?raw'),
    import('../../../../../server/src/NomNomzBot.Infrastructure/Content/Widgets/Theme/overlay-look.js?raw'),
    import('../../../../../server/src/NomNomzBot.Api/Assets/editor/preview-sdk.js?raw'),
  ]);

  return [
    settingsValues.default,
    projectFiles.default,
    lookScript(look.default),
    stub.default,
  ].join('\n');
}

export function loadPreviewSdk(): Promise<string> {
  sdk ??= readPreviewSdk().catch((error: Error) => {
    sdk = null;

    throw error;
  });

  return sdk;
}

function isObject(value: JsonValue | undefined): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function text(value: JsonValue | undefined): string {
  return typeof value === 'string'
    ? value
    : '';
}

function textOrNull(value: JsonValue | undefined): string | null {
  return typeof value === 'string'
    ? value
    : null;
}

function textsOf(value: JsonValue | undefined): string[] {
  return Array.isArray(value)
    ? value.filter((item) => typeof item === 'string')
    : [];
}

function variablesOf(value: JsonValue | undefined): EditorVariables {
  if (!isObject(value))
    return {};

  const entries = Object.entries(value).filter((entry): entry is [string, string] => typeof entry[1] === 'string');

  return Object.fromEntries(entries);
}

function paramsOf(value: JsonValue | undefined): JsonObject | null {
  return isObject(value)
    ? value
    : null;
}

function decodeEntry(entry: JsonObject): FrameMessage | null {
  switch (entry.kind) {
    case 'console':
      return {
        kind: 'console',
        level: text(entry.level),
        text: text(entry.text),
        stack: text(entry.stack),
        at: typeof entry.at === 'number'
          ? entry.at
          : Date.now(),
      };
    case 'previewAction':
      return {
        kind: 'previewAction',
        requestId: text(entry.requestId),
        actionType: text(entry.actionType),
        params: paramsOf(entry.params),
        variables: variablesOf(entry.variables),
      };
    case 'action':
      return {
        kind: 'action',
        actionType: text(entry.actionType),
        params: paramsOf(entry.params),
        variables: variablesOf(entry.variables),
        ran: entry.ran === true,
        errorCode: textOrNull(entry.errorCode),
      };
    case 'error':
      return {
        kind: 'error',
        message: text(entry.message),
        stack: text(entry.stack),
      };
    case 'subscriptions':
      return { kind: 'subscriptions', events: textsOf(entry.events) };
    case 'claim':
      return { kind: 'claim', key: text(entry.key) };
    case 'data':
      return {
        kind: 'data',
        what: text(entry.what),
        key: textOrNull(entry.key),
      };
    default:
      return null;
  }
}

/** The SDK's `{ __nnzPreview: entry }` message, checked; anything else is null. */
export function decodeFrameMessage(data: JsonValue | undefined): FrameMessage | null {
  if (!isObject(data))
    return null;

  const entry = data.__nnzPreview;

  return isObject(entry)
    ? decodeEntry(entry)
    : null;
}
