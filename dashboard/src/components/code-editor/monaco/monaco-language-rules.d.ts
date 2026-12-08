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

// monaco-editor ships no types for its text compare, nor for the rules of its languages.
declare module 'monaco-editor/editor/common/diff/linesDiffComputers.js' {
  import type { Range } from 'monaco-editor';

  type Change = { innerChanges?: { originalRange: Range; modifiedRange: Range }[] };

  type Options = {
    ignoreTrimWhitespace: boolean;
    maxComputationTimeMs: number;
    computeMoves: boolean;
  };

  export const linesDiffComputers: {
    getDefault: () => {
      computeDiff: (
        before: readonly string[],
        after: readonly string[],
        options: Options,
      ) => { changes: readonly Change[] };
    };
  };
}

// emmet has types, but its package.json does not name them.
declare module 'emmet' {
  type SyntaxType = 'markup' | 'stylesheet';

  type Options = {
    'output.indent': string;
    'output.field': (index: number, placeholder: string) => string;
  };

  export default function expand(
    abbreviation: string,
    config: { type: SyntaxType; options: Options },
  ): string;

  export function extract(
    line: string,
    position: number,
    options: { type: SyntaxType; lookAhead: boolean },
  ): { abbreviation: string; start: number } | undefined;
}

declare module 'monaco-editor/languages/definitions/css/css.js' {
  import type { languages } from 'monaco-editor';

  export const conf: languages.LanguageConfiguration;
}

declare module 'monaco-editor/languages/definitions/html/html.js' {
  import type { languages } from 'monaco-editor';

  export const conf: languages.LanguageConfiguration;
}

declare module 'monaco-editor/languages/definitions/typescript/typescript.js' {
  import type { languages } from 'monaco-editor';

  export const conf: languages.LanguageConfiguration;
}
