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

import * as monaco from 'monaco-editor/editor/editor.api.js';
import { afterEach, beforeAll, describe, expect, it } from 'vitest';
import { effectScope } from 'vue';
import { useWorkspaceModels, type WorkspaceModels } from '../useWorkspaceModels';

const FILES = {
  'index.vue': '<template><p>hi</p></template>\n',
  'lib/helper.ts': 'export const two: number = 2;\n',
  'components/Badge.vue': '<template><b /></template>\n',
} as const satisfies Record<string, string>;

const scopes: ReturnType<typeof effectScope>[] = [];

function open(files: Record<string, string>): WorkspaceModels {
  const scope = effectScope();

  scopes.push(scope);

  return scope.run(() => useWorkspaceModels(monaco, files))!;
}

// registerVueLanguage registers these before the workspace makes its models; a model made before gets plaintext.
beforeAll(() => {
  monaco.languages.register({ id: 'vue', extensions: ['.vue'] });
  monaco.languages.register({ id: 'typescript', extensions: ['.ts'] });
});

afterEach(() => {
  scopes.splice(0).forEach((scope) => scope.stop());
});

describe('useWorkspaceModels', () => {
  it('makes one model per file, at its file URI, with its text and language', () => {
    const models = open(FILES);

    expect(models.paths).toEqual(['components/Badge.vue', 'index.vue', 'lib/helper.ts']);

    const helper = models.modelOf('lib/helper.ts');

    expect(helper?.uri.toString()).toBe('file:///lib/helper.ts');
    expect(helper?.getValue()).toBe(FILES['lib/helper.ts']);
    expect(helper?.getLanguageId()).toBe('typescript');
    expect(models.pathOf(monaco.Uri.parse('file:///components/Badge.vue'))).toBe('components/Badge.vue');
  });

  it('puts an edit made in a model into the files that Save sends', () => {
    const models = open(FILES);
    const index = models.modelOf('index.vue');

    index?.setValue('<template><p>edited</p></template>\n');

    expect(models.snapshot()).toEqual({
      ...FILES,
      'index.vue': '<template><p>edited</p></template>\n',
    });
  });

  it('removes its models from Monaco when its scope ends', () => {
    open(FILES);
    expect(monaco.editor.getModel(monaco.Uri.parse('file:///index.vue'))).not.toBeNull();

    scopes.splice(0).forEach((scope) => scope.stop());

    expect(monaco.editor.getModels().map((model) => model.uri.toString())).not.toContain('file:///index.vue');
  });
});
