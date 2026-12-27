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

import { namedPollers } from '../named-pollers';

RuleTester.afterAll = afterAll;
RuleTester.describe = describe;
RuleTester.it = it;
RuleTester.itOnly = it.only;

const tester = new RuleTester();
const options: [{ allow: string[] }] = [{ allow: ['useKnown'] }];

tester.run('named-pollers', namedPollers, {
  valid: [
    { code: 'function useKnown() { return useQuery({ refetchInterval: 1000 }) }', options },
    { code: 'function useKnown(id) { return channelQuery(id, key, read, 1000) }', options },
    { code: 'function useOther(id) { return channelQuery(id, key, read) }', options },
  ],
  invalid: [
    {
      code: 'function useOther() { return useQuery({ refetchInterval: 1000 }) }',
      options,
      errors: [{ messageId: 'poller', data: { name: 'useOther' } }],
    },
    {
      code: 'function useOther(id) { return channelQuery(id, key, read, 1000) }',
      options,
      errors: [{ messageId: 'poller', data: { name: 'useOther' } }],
    },
  ],
});
