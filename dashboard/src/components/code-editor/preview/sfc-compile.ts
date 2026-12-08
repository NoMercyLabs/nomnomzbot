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

// One single-file component compiled the way the server compiles it (server preview.js compileVueFile):
// <script setup> with the template inlined, a stable scope id, scoped <style> injected at run time. The output
// keeps its TS syntax; the bundler strips it with the 'ts' loader.
import type { CompilerError, SFCDescriptor, SFCScriptBlock } from '@vue/compiler-sfc';
import { createSourceMap, type SourceMap } from './source-map';
import type { VueSfcApi } from './toolchain';

/** A compile problem with the author's line, when the compiler knows it. */
export class SfcCompileError extends Error {
  constructor(message: string, readonly line: number | undefined) {
    super(message);
  }
}

type Compile = {
  sfc: VueSfcApi;
  path: string;
  descriptor: SFCDescriptor;
  id: string;
  scoped: boolean;
  // The compiled script's lines are not the author's: its map takes a stack line back, per file.
  maps: Map<string, SourceMap>;
};

const RENDER_EXPORT = /\bexport (?=function render\b)/;
const HELPER_CALL = /^_[a-z]\w*\(+/i;

function messageOf(problem: CompilerError | SyntaxError): string {
  return problem.message;
}

function lineOf(problem: CompilerError | SyntaxError): number | undefined {
  return 'loc' in problem
    ? problem.loc?.start.line
    : undefined;
}

function scopeIdOf(path: string): string {
  let hash = 0;

  for (let index = 0; index < path.length; index++) {
    hash = ((hash << 5) - hash + path.charCodeAt(index)) | 0;
  }

  return Math.abs(hash).toString(36);
}

// Vue maps what the author wrote, not the calls it puts around it. So an error in `_renderList(` of a v-for got the
// place before it, which is the closing tag. The place of the call's first value is the line to show.
function helperAwareMap(compiled: SFCScriptBlock): SourceMap | null {
  const map = createSourceMap(compiled.map);

  if (!map)
    return null;

  const lines = compiled.content.split('\n');

  return {
    lookup(line, column) {
      const call = HELPER_CALL.exec(lines[line - 1]?.slice(column) ?? '')?.[0] ?? '';

      return map.lookupExact(line, column + call.length) ?? map.lookup(line, column);
    },
    lookupExact: map.lookupExact,
  } as const satisfies SourceMap;
}

// The compiled script rewritten so the component is bound to __sfc_main.
function boundScript(compile: Compile, compiled: SFCScriptBlock): string {
  const map = helperAwareMap(compiled);

  if (map) {
    compile.maps.set(compile.path, map);
  }

  // rewriteDefault re-parses the compiled script, which is still TS, so it needs the plugin too.
  return compile.sfc.rewriteDefault(compiled.content, '__sfc_main', ['typescript']);
}

// <script setup> (with or without a plain <script> beside it) inlines the template into setup().
function setupScript(compile: Compile): string {
  const compiled = compile.sfc.compileScript(compile.descriptor, {
    id: compile.id,
    inlineTemplate: true,
    templateOptions: { scoped: compile.scoped },
    babelParserPlugins: ['typescript'],
  });

  return boundScript(compile, compiled);
}

function bindingsOf(compile: Compile): { code: string; bindings: SFCScriptBlock['bindings'] } {
  if (!compile.descriptor.script) {
    return { code: 'const __sfc_main = {};', bindings: undefined };
  }

  const compiled = compile.sfc.compileScript(compile.descriptor, {
    id: compile.id,
    babelParserPlugins: ['typescript'],
  });

  return { code: boundScript(compile, compiled), bindings: compiled.bindings };
}

// Only <script setup> can inline a template. A plain <script>, or none (Vue's parser also drops an empty
// <script setup>), gets its template compiled on its own and attached as the render function.
function optionsComponent(compile: Compile): string {
  const { code, bindings } = bindingsOf(compile);
  const template = compile.descriptor.template;

  if (!template)
    return code;

  const compiled = compile.sfc.compileTemplate({
    source: template.content,
    filename: compile.path,
    id: compile.id,
    scoped: compile.scoped,
    slotted: compile.descriptor.slotted,
    compilerOptions: {
      scopeId: compile.scoped
        ? `data-v-${compile.id}`
        : undefined,
      bindingMetadata: bindings,
    },
  });
  const problem = compiled.errors[0];

  if (problem !== undefined) {
    const message = typeof problem === 'string'
      ? problem
      : messageOf(problem);
    const line = typeof problem === 'string'
      ? undefined
      : lineOf(problem);

    throw new SfcCompileError(message, (line ?? 1) + template.loc.start.line - 1);
  }

  return `${code}\n${compiled.code.replace(RENDER_EXPORT, '')}\n__sfc_main.render = render;`;
}

function styleCode(compile: Compile): string {
  const css = compile.descriptor.styles
    .map((style) => compile.sfc.compileStyle({
      source: style.content,
      filename: compile.path,
      id: compile.id,
      scoped: style.scoped,
    }).code)
    .join('');

  return css === ''
    ? ''
    : `\n;(function(){var __st=document.createElement("style");__st.textContent=${JSON.stringify(css)};document.head.appendChild(__st);})();`;
}

/** The SFC as a module whose default export is the component. Throws SfcCompileError on a bad file. */
export function compileVueFile(
  sfc: VueSfcApi,
  path: string,
  source: string,
  maps: Map<string, SourceMap>,
): string {
  const parsed = sfc.parse(source, { filename: path });
  const problem = parsed.errors[0];

  if (problem !== undefined) {
    throw new SfcCompileError(messageOf(problem), lineOf(problem));
  }

  const id = scopeIdOf(path);
  const scoped = parsed.descriptor.styles.some((style) => style.scoped);
  const compile = {
    sfc,
    path,
    descriptor: parsed.descriptor,
    id,
    scoped,
    maps,
  } as const satisfies Compile;
  const script = parsed.descriptor.scriptSetup
    ? setupScript(compile)
    : optionsComponent(compile);
  const scopeId = scoped
    ? `\n__sfc_main.__scopeId = "data-v-${id}";`
    : '';

  return `${script}${scopeId}${styleCode(compile)}\nexport default __sfc_main;`;
}
