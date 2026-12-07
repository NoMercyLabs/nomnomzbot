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

// Vue's browser build reads an & in a template through a page element, and a worker has no page: the whole file then
// lost its type checks and folds. This is the decoder Vue's own server build uses.
import { parserOptions } from '@vue/compiler-dom';
import { decodeHTML, decodeHTMLAttribute } from 'entities/decode';

export function decodeTemplateTextWithoutPage(): void {
  parserOptions.decodeEntities = (text, asAttribute) =>
    asAttribute
      ? decodeHTMLAttribute(text)
      : decodeHTML(text);
}
