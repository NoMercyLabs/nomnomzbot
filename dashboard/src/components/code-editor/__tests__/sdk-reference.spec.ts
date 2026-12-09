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

// The server emitter's output for a command script: the text the editor type-checks against.
import SCRIPT_SDK from '../../../../e2e/fixtures/sdk/script-command.d.ts.txt?raw';
import { buildSdkReference, type SdkNode } from '../sdk-reference';

const tree = buildSdkReference(SCRIPT_SDK);

function root(name: string): SdkNode {
  const found = tree.find((node) => node.name === name);

  if (!found)
    throw new Error(`no root named ${name}`);

  return found;
}

describe('buildSdkReference', () => {
  it('lists every global the declarations name, functions and classes too', () => {
    const names = tree.map((node) => node.name);

    for (const global of ['bot', 'console', 'NomNomz', 'crypto', 'performance', 'setTimeout', 'setInterval',
      'clearTimeout',
      'clearInterval', 'queueMicrotask', 'URL', 'URLSearchParams', 'TextEncoder', 'TextDecoder', 'btoa', 'atob',
      'structuredClone', 'AbortSignal', 'AbortController', 'Headers', 'Response', 'fetch']) {
      expect(names).toContain(global);
    }
  });

  it('lists a function with its signature and doc', () => {
    expect(root('fetch')).toMatchObject({
      kind: 'function',
      path: 'fetch',
      signatures: ['function fetch(input: string | URL, init?: RequestInit): Promise<Response>'],
    });

    expect(root('setTimeout').doc).toContain('Calls handler once after the delay');
  });

  it('lists a class with its constructor, static calls and members, each with its doc', () => {
    const url = root('URL');
    const members = Object.fromEntries(url.children.map((child) => [child.name, child]));

    expect(url.kind).toBe('class');
    expect(url.children.find((child) => child.name === 'constructor')?.signatures[0]).toBe('constructor(url: string | URL, base?: string | URL)');

    expect(members.canParse).toMatchObject({
      kind: 'method',
      path: 'URL.canParse',
      doc: 'True when new URL(url, base) would succeed.',
    });

    expect(members.href).toMatchObject({ kind: 'property', path: 'URL.href' });
    expect(members.origin?.signatures[0]).toBe('readonly origin: string');
  });

  it('keeps the namespaces of a const root nested as before', () => {
    const sdk = root('NomNomz');

    expect(sdk.kind).toBe('namespace');
    expect(sdk.children.find((child) => child.name === 'random')?.children.map((child) => child.name)).toContain('pick');
  });
});
