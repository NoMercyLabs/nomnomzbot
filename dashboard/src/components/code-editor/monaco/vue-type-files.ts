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
// references by `@vue/language-core/types/<file>`, and the `vue` packages it imports.
// import.meta.glob needs its options as a literal, so they repeat.
const languageCoreTypes = import.meta.glob<string>('/node_modules/@vue/language-core/types/*.d.ts', {
  eager: true,
  query: '?raw',
  import: 'default',
});

const vuePackages = import.meta.glob<string>(
  [
    '/node_modules/vue/package.json',
    '/node_modules/vue/dist/vue.d.{ts,mts}',
    '/node_modules/@vue/{runtime-dom,runtime-core,reactivity,shared,compiler-dom,compiler-core}/package.json',
    '/node_modules/@vue/{runtime-dom,runtime-core,reactivity,shared,compiler-dom,compiler-core}/dist/*.d.ts',
    '/node_modules/csstype/{package.json,index.d.ts}',
  ],
  {
    eager: true,
    query: '?raw',
    import: 'default',
  },
);

/** Absolute path in the worker's file system, to file text. */
export const vueTypeFiles = {
  ...languageCoreTypes,
  ...vuePackages,
} as const satisfies Readonly<Record<string, string>>;
