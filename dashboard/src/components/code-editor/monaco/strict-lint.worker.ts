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

// The strict rules in their own thread, so a check never holds up typing or the type checks.
import { start } from 'monaco-editor/editor/editor.worker.start.js';
import type { worker } from 'monaco-editor/editor/editor.api.js';
import { fix, lint } from 'virtual:strict-lint';
import type { StrictLintWorker, StrictWarning } from './strict-rules';

function createStrictLint(ctx: worker.IWorkerContext) {
  function read(uri: string) {
    const model = ctx.getMirrorModels().find((one) => one.uri.toString() === uri);

    return model && { code: model.getValue(), path: model.uri.path };
  }

  return {
    async warningsOf(uri) {
      const file = read(uri);

      if (!file)
        return [];

      return lint(file.code, file.path)
        // Without a rule it is a syntax error, which the type checks already show.
        .filter((message) => message.ruleId !== null)
        .map((message) => ({
          rule: message.ruleId ?? '',
          message: message.message,
          line: message.line,
          column: message.column,
          endLine: message.endLine ?? message.line,
          endColumn: message.endColumn ?? message.column + 1,
          fix: message.fix && {
            start: message.fix.range[0],
            end: message.fix.range[1],
            text: message.fix.text,
          },
        } as const satisfies StrictWarning));
    },
    async fixedText(uri) {
      const file = read(uri);

      return file && fix(file.code, file.path);
    },
  } as const satisfies StrictLintWorker;
}

start(createStrictLint);
