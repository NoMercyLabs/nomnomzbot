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

// The declaration files a `.vue` file needs to type-check: the helpers the generated code
// references by `@vue/language-core/types/<file>`, and the `vue` and VueUse packages it imports.
// import.meta.glob needs its options as a literal, so they repeat.
// The shared half of VueUse sits in a nested node_modules, which a glob never enters.
import vueUseSharedPackage from '/node_modules/@vueuse/core/node_modules/@vueuse/shared/package.json?raw';
import vueUseSharedTypes from '/node_modules/@vueuse/core/node_modules/@vueuse/shared/dist/index.d.ts?raw';
import { withoutBrowserSpeech } from './vueuse-speech';

const languageCoreTypes = import.meta.glob<string>('/node_modules/@vue/language-core/types/*.d.ts', {
  eager: true,
  query: '?raw',
  import: 'default',
});

const vuePackages = import.meta.glob<string>(
  [
    '/node_modules/vue/package.json',
    '/node_modules/vue/dist/vue.d.{ts,mts}',
    // The types of the plain HTML tags in a template.
    '/node_modules/vue/jsx-runtime/{package.json,index.d.ts}',
    '/node_modules/@vue/{runtime-dom,runtime-core,reactivity,shared,compiler-dom,compiler-core}/package.json',
    '/node_modules/@vue/{runtime-dom,runtime-core,reactivity,shared,compiler-dom,compiler-core}/dist/*.d.ts',
    '/node_modules/csstype/{package.json,index.d.ts}',
    '/node_modules/@vueuse/core/{package.json,dist/index.d.ts}',
  ],
  {
    eager: true,
    query: '?raw',
    import: 'default',
  },
);

const VUEUSE_TYPES = '/node_modules/@vueuse/core/dist/index.d.ts';

/** Absolute path in the worker's file system, to file text. */
export const vueTypeFiles = {
  ...languageCoreTypes,
  ...vuePackages,
  [VUEUSE_TYPES]: withoutBrowserSpeech(vuePackages[VUEUSE_TYPES] ?? ''),
  '/node_modules/@vueuse/shared/package.json': vueUseSharedPackage,
  '/node_modules/@vueuse/shared/dist/index.d.ts': vueUseSharedTypes,
} as const satisfies Readonly<Record<string, string>>;
