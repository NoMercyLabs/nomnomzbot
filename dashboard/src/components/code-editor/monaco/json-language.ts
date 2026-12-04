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

// Monaco's JSON service, for the event tabs: syntax errors and the sample schema as markers. Shiki colors
// JSON (syntax-highlighting.ts), so the service's own tokens and color boxes stay off.
// The module language/json/monaco.contribution.js re-exports; this path carries the types.
import { jsonDefaults } from 'monaco-editor/languages/features/json/register.js';
import type { SampleSchema } from '../fire/event-sample-schema';
import { installWorkerEnvironment } from './worker-environment';

export type JsonSchemaBinding = {
  uri: string;
  fileMatch: string[];
  schema: SampleSchema;
};

installWorkerEnvironment();

jsonDefaults.setModeConfiguration({
  ...jsonDefaults.modeConfiguration,
  tokens: false,
  colors: false,
});

export function setJsonSchemas(schemas: readonly JsonSchemaBinding[]): void {
  jsonDefaults.setDiagnosticsOptions({
    ...jsonDefaults.diagnosticsOptions,
    validate: true,
    allowComments: false,
    schemas: [...schemas],
  });
}
