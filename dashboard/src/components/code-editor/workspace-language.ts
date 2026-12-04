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

import type { IDisposable } from 'monaco-editor/editor/editor.api.js';
import type { InjectionKey } from 'vue';
import type { EditorContext } from './editor-languages';
import { registerVueLanguage, type VirtualFiles } from './monaco/register-vue-language';

/** Sets up the language services; must register the languages before it first awaits. */
export type LanguageSetup = (
  declarations: VirtualFiles,
  context: EditorContext,
) => Promise<IDisposable>;

/** Lets a test page swap the setup out, to show the type checks fail without it. */
export const languageSetupKey: InjectionKey<LanguageSetup> = Symbol('code-editor-language-setup');

export const defaultLanguageSetup: LanguageSetup = registerVueLanguage;

const SDK_TYPES_PATH = '/nnz-sdk.d.ts';

export function sdkDeclarations(sdkTypes: string): VirtualFiles {
  return sdkTypes
    ? { [SDK_TYPES_PATH]: sdkTypes }
    : {};
}
