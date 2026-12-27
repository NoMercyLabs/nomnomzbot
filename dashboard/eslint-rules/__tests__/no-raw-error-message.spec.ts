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

import { RuleTester } from '@typescript-eslint/rule-tester';
import { afterAll, describe, it } from 'vitest';

import { noRawErrorMessage } from '../no-raw-error-message';

RuleTester.afterAll = afterAll;
RuleTester.describe = describe;
RuleTester.it = it;
RuleTester.itOnly = it.only;

const tester = new RuleTester();
const options: [{ baseline: Record<string, number> }] = [{ baseline: { 'views/Old.ts': 1 } }];

tester.run('no-raw-error-message', noRawErrorMessage, {
  valid: [
    { code: 'show(errorText(error, t))', options },
    { code: 'show(chatLine.message)', options },
    {
      code: 'show(error.message)',
      options,
      filename: 'src/views/Old.ts',
    },
  ],
  invalid: [
    {
      code: 'show(error.message)',
      options,
      errors: [{ messageId: 'raw' }],
    },
    {
      code: 'show(query.error.value?.message)',
      options,
      errors: [{ messageId: 'raw' }],
    },
    {
      code: 'show(error.message); show(loadError.message)',
      options,
      filename: 'src/views/Old.ts',
      errors: [{ messageId: 'raw' }],
    },
    {
      code: 'show(errorText(error, t))',
      options,
      filename: 'src/views/Old.ts',
      errors: [{ messageId: 'shrink', data: { found: 0 } }],
    },
  ],
});
