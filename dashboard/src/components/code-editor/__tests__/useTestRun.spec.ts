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

import { describe, expect, it } from 'vitest';

import type { BuildError } from '@/composables/useEditorBridge';

import { useEditorConsole } from '../useEditorConsole';
import { useTestRun } from '../useTestRun';

const COMPILE_ERROR = {
  code: 'TS2304',
  message: 'Cannot find name nope.',
  file: 'lib/util.ts',
  line: 4,
  column: 9,
} as const satisfies BuildError;

describe('useTestRun compile refusal', () => {
  it('keeps the file, line and column of a refused run so its line can be underlined', async () => {
    const run = useTestRun(
      async () => ({
        ok: false,
        message: 'The script does not compile.',
        errors: [COMPILE_ERROR],
      }),
      () => ({ 'index.ts': '' }),
      useEditorConsole(),
    );

    await run.start();

    expect(run.state.value).toEqual({ kind: 'refused', message: 'The script does not compile.' });
    expect(run.errors.value).toEqual([COMPILE_ERROR]);
  });

  it('clears the errors of the last run when the next run is refused without any', async () => {
    let refused = false;
    const run = useTestRun(
      async () =>
        refused
          ? { ok: false, message: 'Slow down' }
          : {
              ok: false,
              message: 'no',
              errors: [COMPILE_ERROR],
            },
      () => ({ 'index.ts': '' }),
      useEditorConsole(),
    );

    await run.start();
    refused = true;
    await run.start();

    expect(run.errors.value).toEqual([]);
  });
});
