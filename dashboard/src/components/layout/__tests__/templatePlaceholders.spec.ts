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

import type { TemplateHelper } from '@/api/templates';
import { unknownPlaceholders } from '@/components/layout/templatePlaceholders';

const helpers: TemplateHelper[] = [
  {
    key: 'text.upper',
    descriptionKey: 'template.helper.text_upper',
    sample: 'HELLO',
    takesInput: true,
  },
  {
    key: 'user',
    descriptionKey: 'template.helper.user',
    sample: 'DukaSoft',
  },
];

describe('unknownPlaceholders', () => {
  it('warns only for text after a colon on a helper that cannot read it', () => {
    const text = '{text.upper:hello} {txt.upper:hello} {user:hello}';

    expect(unknownPlaceholders(text, helpers)).toEqual([
      '{txt.upper:hello}',
      '{user:hello}',
    ]);
  });
});
